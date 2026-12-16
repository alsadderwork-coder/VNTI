using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Identity;

namespace Vnti.Api.Main.Home;

public sealed class HomeSeedOptions
{
    public List<HomeSeedAccount> Accounts { get; set; } = [];
}

public sealed class HomeSeedAccount
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
}

/// <summary>Seeds platform staff accounts for the pilot. Idempotent; refuses to run in Production.</summary>
public sealed class HomeSeeder(IServiceScopeFactory scopes, HomeSeedOptions options, IWebHostEnvironment environment) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (environment.IsProduction())
        {
            throw new InvalidOperationException("Seeding is not allowed in Production.");
        }

        using var scope = scopes.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<UnitOfWork>();
        var auth = scope.ServiceProvider.GetRequiredService<SvcAccountAuth>();
        foreach (var account in options.Accounts)
        {
            var email = SvcAccountAuth.NormaliseEmail(account.Email);
            if (!await unitOfWork.Session.Query<UserAccount>().AnyAsync(a => a.Email == email, cancellationToken))
            {
                await auth.CreateAsync(AccountKind.Platform, account.Email, account.Password, account.Role, account.DisplayName, null, emailVerified: true, cancellationToken);
            }
        }

        await unitOfWork.CommitAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
