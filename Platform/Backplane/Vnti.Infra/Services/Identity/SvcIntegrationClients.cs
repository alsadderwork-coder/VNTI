using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NHibernate;
using NHibernate.Linq;
using Vnti.Contracts.Federation;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Security;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Security;
using Vnti.Infra.Security.Tokens;
using Vnti.Infra.Services.Audit;

namespace Vnti.Infra.Services.Identity;

public sealed record IntegrationClientView(
    Guid Id,
    string ClientId,
    string? MemberCountry,
    string Name,
    string? Description,
    IReadOnlyList<string> Scopes,
    IReadOnlyList<string> Networks,
    IntegrationClientStatus Status,
    string CreatedBy,
    DateTimeOffset CreatedAt,
    string ChangedBy,
    string? ApprovedBy,
    DateTimeOffset? ApprovedAt,
    DateTimeOffset? SecretRotatedAt,
    bool HasTotpKey,
    DateTimeOffset? TotpRotatedAt,
    DateTimeOffset? LastUsedAt,
    string? LastUsedFrom,
    IReadOnlyList<string>? Roles = null,
    DateTimeOffset? AccessFrom = null,
    DateTimeOffset? AccessUntil = null)
{
    /// <summary>Who created and approved it, by name. Filled in the list only; null when the account no longer exists.</summary>
    public string? CreatedByName { get; init; }

    public string? ApprovedByName { get; init; }
}

/// <param name="MemberCountry">The member country this client is for, or null for an outside system. Read at creation only.</param>
/// <param name="Roles">ADR-055: roles an outside system holds; it gets those of their permissions an outside system may hold.</param>
public sealed record IntegrationClientInput(string Name, string? Description, IReadOnlyList<string> Scopes, IReadOnlyList<string> Networks, string? MemberCountry = null, IReadOnlyList<string>? Roles = null, DateTimeOffset? AccessFrom = null, DateTimeOffset? AccessUntil = null);

/// <summary>A role an outside system may hold, with the permissions it would get from it.</summary>
public sealed record ClientRoleOption(string Code, string Name, IReadOnlyList<string> Permissions);

/// <summary>The client with what was just generated, returned once: both at creation, one of them at a renewal. Never shown again.</summary>
public sealed record IntegrationClientSecret(IntegrationClientView Client, string? Secret, string? TotpKey);

/// <summary>What the editor offers: the members without a grant yet, and the permissions for each kind of client.</summary>
public sealed record IntegrationClientOptions(IReadOnlyList<string> Members, IReadOnlyList<PermissionModuleDescriptor> CountryModules, IReadOnlyList<PermissionModuleDescriptor> SystemModules, IReadOnlyList<ClientRoleOption>? SystemRoles = null);

public sealed record IntegrationTokenResult(string AccessToken, int ExpiresInSeconds, IReadOnlyList<string> Scopes);

/// <summary>
/// Integration clients of this node: the member countries it lets send messages and the outside systems it lets call its
/// API (ADR-039, ADR-047). A token needs the client id, the secret (kept as a SHA-256 hash, compared in constant time), a
/// TOTP code that has not been used before, and a listed address. A new client, and any change to its permissions or
/// networks, needs a second administrator's approval. Every refusal is audited with the address it came from. Each
/// change to a member country's grant is sent to this country's traveller service, without secrets.
/// </summary>
public sealed class SvcIntegrationClients(
    UnitOfWork unitOfWork,
    SvcAudit audit,
    SvcAccessToken tokens,
    GrantTokenService grantTokens,
    FieldProtector protector,
    IMemberDirectory directory,
    TimeProvider timeProvider,
    string countryCode)
{
    public const int MaxNetworks = 20;
    public const string SubjectPrefix = "client:";

    public async Task<IReadOnlyList<IntegrationClientView>> ListAsync(CancellationToken cancellationToken)
    {
        var clients = await unitOfWork.Session.Query<IntegrationClient>().OrderBy(c => c.Name).ToListAsync(cancellationToken);
        var people = clients.SelectMany(c => new[] { c.CreatedBy, c.ApprovedBy }).Select(AccountId).OfType<Guid>().Distinct().ToList();
        var names = people.Count == 0 ? [] : (await unitOfWork.Session.Query<UserAccount>().Where(a => people.Contains(a.Id)).Select(a => new { a.Id, a.DisplayName }).ToListAsync(cancellationToken)).ToDictionary(a => a.Id, a => a.DisplayName);
        string? NameOf(string? actor) => AccountId(actor) is { } id ? names.GetValueOrDefault(id) : null;
        return clients.Select(c => ToView(c) with { CreatedByName = NameOf(c.CreatedBy), ApprovedByName = NameOf(c.ApprovedBy) }).ToList();
    }

    private static Guid? AccountId(string? actor) => Guid.TryParse(actor, out var id) ? id : null;

    /// <summary>Other member countries from the signed member list that have no grant yet, and the permissions per kind of client.</summary>
    public async Task<IntegrationClientOptions> OptionsAsync(CancellationToken cancellationToken)
    {
        var granted = await unitOfWork.Session.Query<IntegrationClient>().Where(c => c.MemberCountry != null).Select(c => c.MemberCountry).ToListAsync(cancellationToken);
        return new IntegrationClientOptions(OtherMembers(directory, countryCode).Except(granted.OfType<string>(), StringComparer.Ordinal).ToList(), PermissionCatalogue.ClientModules(memberCountry: true), PermissionCatalogue.ClientModules(memberCountry: false), await SystemRolesAsync(cancellationToken));
    }

    /// <summary>ADR-055: active roles that give an outside system at least one permission, with those permissions.</summary>
    public async Task<IReadOnlyList<ClientRoleOption>> SystemRolesAsync(CancellationToken cancellationToken)
    {
        var options = new List<ClientRoleOption>();
        var session = unitOfWork.Session;
        var custom = await session.Query<StaffRole>().Where(r => r.Active).Select(r => new { r.Code, r.Name }).ToListAsync(cancellationToken);
        var codes = Roles.StaffRolesFor(platform: false).Where(c => c != Roles.TechnicalAdmin).Select(c => (Code: c, Name: Roles.BuiltIn[c].En))
            .Concat(custom.Where(r => !Roles.Exists(r.Code)).Select(r => (r.Code, r.Name)))
            .Select(r => (r.Code, Name: custom.FirstOrDefault(c => c.Code == r.Code)?.Name ?? r.Name));
        foreach (var (code, name) in codes)
        {
            var permissions = (await AccessResolver.RolePermissionsAsync(session, code, cancellationToken)).Where(PermissionCatalogue.IntegrationAssignable).ToList();
            if (permissions.Count > 0)
            {
                options.Add(new ClientRoleOption(code, name, permissions));
            }
        }

        return options;
    }

    /// <summary>
    /// ADR-055: what a client holds: its own permissions plus, for an outside system, its roles' permissions that an
    /// outside system may hold. Read at token time, so a role change applies from the client's next token.
    /// </summary>
    public static async Task<IReadOnlyList<string>> EffectiveScopesAsync(ISession session, IntegrationClient client, CancellationToken cancellationToken)
    {
        var scopes = AccessResolver.Parse(client.ScopesJson).ToHashSet(StringComparer.Ordinal);
        if (client.MemberCountry is null)
        {
            foreach (var role in AccessResolver.Parse(client.RolesJson))
            {
                scopes.UnionWith((await AccessResolver.RolePermissionsAsync(session, role, cancellationToken)).Where(PermissionCatalogue.IntegrationAssignable));
            }
        }

        return scopes.Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>Every other country with a deployment in the signed member list.</summary>
    public static IReadOnlyList<string> OtherMembers(IMemberDirectory directory, string countryCode) =>
        directory.Nodes().Concat(directory.HomeServices()).Select(Deployments.CountryOf).OfType<string>()
            .Where(c => !string.Equals(c, countryCode, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

    public async Task<IntegrationClientSecret> CreateAsync(IntegrationClientInput input, string actor, CancellationToken cancellationToken)
    {
        var member = string.IsNullOrWhiteSpace(input.MemberCountry) ? null : input.MemberCountry.Trim().ToUpperInvariant();
        if (member is not null)
        {
            if (!OtherMembers(directory, countryCode).Contains(member, StringComparer.Ordinal))
            {
                throw ServiceProblemException.Invalid("memberCountry", $"'{member}' is not another country in the member list");
            }

            if (await unitOfWork.Session.Query<IntegrationClient>().AnyAsync(c => c.MemberCountry == member, cancellationToken))
            {
                throw ServiceProblemException.Conflict("member-has-grant", $"{member} already has a grant; change that one");
            }
        }

        var clientId = $"ic-{countryCode.ToLowerInvariant()}-{SvcAccountAuth.Base64UrlToken(9).ToLowerInvariant().Replace('_', 'x').Replace('-', 'y')}";
        return await AddAsync(clientId, member, input, SvcAccountAuth.Base64UrlToken(32), Totp.NewKey(), actor, cancellationToken);
    }

    /// <summary>Demo setup only (never called in Production): an approved grant with a credential both countries already hold.</summary>
    public async Task SeedCountryGrantAsync(string clientId, string member, string secret, string totpKey, IReadOnlyList<string> networks, CancellationToken cancellationToken)
    {
        if (await unitOfWork.Session.Query<IntegrationClient>().AnyAsync(c => c.MemberCountry == member, cancellationToken))
        {
            return;
        }

        var permissions = PermissionCatalogue.ClientModules(memberCountry: true).SelectMany(m => m.Permissions).Select(p => p.Code).ToList();
        var issued = await AddAsync(clientId, member, new IntegrationClientInput($"Member country {member}", "Seeded by the demo setup", permissions, networks, member), secret, totpKey, "seed", cancellationToken);
        await ApproveAsync(issued.Client.Id, "seed:approver", cancellationToken);
    }

    private async Task<IntegrationClientSecret> AddAsync(string clientId, string? member, IntegrationClientInput input, string secret, string totpKey, string actor, CancellationToken cancellationToken)
    {
        var (scopes, networks, roles) = await CheckAsync(input, member is not null, cancellationToken);
        var client = IntegrationClient.Create(Guid.CreateVersion7(), clientId, member, input.Name.Trim(), input.Description?.Trim(), Hash(secret), protector.Protect(totpKey), Json(scopes), Json(networks), actor, timeProvider.GetUtcNow());
        client.RolesJson = Json(roles);
        client.AccessFrom = input.AccessFrom;
        client.AccessUntil = input.AccessUntil;
        await unitOfWork.Session.SaveAsync(client, cancellationToken);
        await AuditAsync(actor, "integration-client.created", client, $"{(member is null ? "outside system" : $"member country {member}")}; roles {string.Join(", ", roles)}; scopes {string.Join(", ", scopes)}; networks {string.Join(", ", networks)}; period {input.AccessFrom:O} to {input.AccessUntil:O}", cancellationToken);
        await TellHomeAsync(client, cancellationToken);
        return new IntegrationClientSecret(ToView(client), secret, totpKey);
    }

    /// <summary>Changes name, permissions or networks. A change to permissions or networks needs approval again.</summary>
    public async Task<IntegrationClientView> UpdateAsync(Guid id, IntegrationClientInput input, string actor, CancellationToken cancellationToken)
    {
        var client = await GetAsync(id, cancellationToken);
        var (scopes, networks, roles) = await CheckAsync(input, client.MemberCountry is not null, cancellationToken);
        var changed = client.ScopesJson != Json(scopes) || client.NetworksJson != Json(networks) || client.RolesJson != Json(roles) || client.AccessFrom != input.AccessFrom || client.AccessUntil != input.AccessUntil;
        client.Name = input.Name.Trim();
        client.Description = input.Description?.Trim();
        client.ScopesJson = Json(scopes);
        client.NetworksJson = Json(networks);
        client.RolesJson = Json(roles);
        client.AccessFrom = input.AccessFrom;
        client.AccessUntil = input.AccessUntil;
        if (changed)
        {
            // A suspended client stays suspended; it passes approval again when it is reinstated.
            client.Status = client.Status == IntegrationClientStatus.Active ? IntegrationClientStatus.Pending : client.Status;
            client.ChangedBy = actor;
            client.ApprovedBy = null;
            client.ApprovedAt = null;
        }

        await AuditAsync(actor, "integration-client.updated", client, changed ? $"needs approval: roles {string.Join(", ", roles)}; scopes {string.Join(", ", scopes)}; networks {string.Join(", ", networks)}; period {input.AccessFrom:O} to {input.AccessUntil:O}" : "name or description", cancellationToken);
        if (changed)
        {
            await GrantChangedAsync(client, cancellationToken);
        }

        return ToView(client);
    }

    public async Task<IntegrationClientView> ApproveAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var client = await GetAsync(id, cancellationToken);
        if (client.Status != IntegrationClientStatus.Pending)
        {
            throw ServiceProblemException.Conflict("not-pending", "only a pending client is approved");
        }

        if (client.ChangedBy == actor)
        {
            await AuditAsync(actor, "integration-client.approved", client, "approver made the last change", cancellationToken, AuditOutcomes.Denied);
            throw ServiceProblemException.Forbidden("dual-control", "a second administrator must approve the client");
        }

        client.Status = IntegrationClientStatus.Active;
        client.ApprovedBy = actor;
        client.ApprovedAt = timeProvider.GetUtcNow();
        await AuditAsync(actor, "integration-client.approved", client, null, cancellationToken);
        await GrantChangedAsync(client, cancellationToken);
        return ToView(client);
    }

    public async Task<IntegrationClientView> SuspendAsync(Guid id, string reason, string actor, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
        {
            throw ServiceProblemException.Invalid("reason", "record why, at most 500 characters");
        }

        var client = await GetAsync(id, cancellationToken);
        if (client.Status == IntegrationClientStatus.Suspended)
        {
            throw ServiceProblemException.Conflict("already-suspended", "the client is already suspended");
        }

        client.Status = IntegrationClientStatus.Suspended;
        await AuditAsync(actor, "integration-client.suspended", client, reason, cancellationToken);
        await GrantChangedAsync(client, cancellationToken);
        return ToView(client);
    }

    /// <summary>A suspended client returns to pending, so a second administrator decides whether it works again.</summary>
    public async Task<IntegrationClientView> ReinstateAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var client = await GetAsync(id, cancellationToken);
        if (client.Status != IntegrationClientStatus.Suspended)
        {
            throw ServiceProblemException.Conflict("not-suspended", "only a suspended client is reinstated");
        }

        client.Status = IntegrationClientStatus.Pending;
        client.ChangedBy = actor;
        client.ApprovedBy = null;
        client.ApprovedAt = null;
        await AuditAsync(actor, "integration-client.reinstated", client, "awaits approval", cancellationToken);
        await GrantChangedAsync(client, cancellationToken);
        return ToView(client);
    }

    public async Task<IntegrationClientSecret> RotateSecretAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var client = await GetAsync(id, cancellationToken);
        var secret = SvcAccountAuth.Base64UrlToken(32);
        client.SecretHash = Hash(secret);
        client.SecretRotatedAt = timeProvider.GetUtcNow();
        await AuditAsync(actor, "integration-client.secret-rotated", client, null, cancellationToken);
        return new IntegrationClientSecret(ToView(client), secret, null);
    }

    /// <summary>A new TOTP key; codes of the old one stop working at once. The secret stays.</summary>
    public async Task<IntegrationClientSecret> RotateTotpAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var client = await GetAsync(id, cancellationToken);
        var key = Totp.NewKey();
        client.TotpKeyProtected = protector.Protect(key);
        client.TotpLastStep = null;
        client.TotpRotatedAt = timeProvider.GetUtcNow();
        await AuditAsync(actor, "integration-client.totp-rotated", client, null, cancellationToken);
        return new IntegrationClientSecret(ToView(client), null, key);
    }

    /// <summary>
    /// Client credentials grant with a TOTP code. The row is locked while the code is checked, so a code works once even
    /// when two requests bring it together. The caller's address must be in the client's networks. Failures say nothing
    /// about why; the audit trail does. A member country gets a grant token, an outside system an API token.
    /// </summary>
    public async Task<IntegrationTokenResult?> TokenAsync(string clientId, string secret, string? totpCode, IPAddress? from, CancellationToken cancellationToken)
    {
        var id = await unitOfWork.Session.Query<IntegrationClient>().Where(c => c.ClientId == clientId).Select(c => (Guid?)c.Id).SingleOrDefaultAsync(cancellationToken);
        var client = id is null ? null : await unitOfWork.Session.GetAsync<IntegrationClient>(id.Value, LockMode.Upgrade, cancellationToken);
        var address = from is null ? "unknown" : Normalise(from).ToString();
        string? refusal = client is null ? "unknown client"
            : !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(client.SecretHash), Encoding.ASCII.GetBytes(Hash(secret ?? string.Empty))) ? "wrong secret"
            : client.Status != IntegrationClientStatus.Active ? $"client is {client.Status}"
            : !client.InWindow(timeProvider.GetUtcNow()) ? "outside the client's access period"
            : !Allowed(client, from) ? $"address {address} is not in the client's networks"
            : client.TotpKeyProtected is null ? "client has no TOTP key yet"
            : null;
        if (refusal is null)
        {
            var step = Totp.Match(protector.Unprotect(client!.TotpKeyProtected!), totpCode, timeProvider.GetUtcNow(), client.TotpLastStep);
            client.TotpLastStep = step ?? client.TotpLastStep;
            refusal = step is null ? "wrong or already used TOTP code" : null;
        }

        if (refusal is not null)
        {
            await audit.AppendAsync(unitOfWork.Session, new AuditEntry($"{SubjectPrefix}{clientId}", "integration-client.token", AuditOutcomes.Denied, countryCode, Roles.Integration, TargetType: nameof(IntegrationClient), TargetId: clientId, Reason: $"{refusal} (from {address})"), cancellationToken);
            return null;
        }

        var issued = client!;
        var scopes = await EffectiveScopesAsync(unitOfWork.Session, issued, cancellationToken);
        issued.LastUsedAt = timeProvider.GetUtcNow();
        issued.LastUsedFrom = address;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry($"{SubjectPrefix}{clientId}", "integration-issued.token", AuditOutcomes.Succeeded, countryCode, Roles.Integration, TargetType: nameof(IntegrationClient), TargetId: clientId, Reason: $"from {address}"), cancellationToken);
        return issued.MemberCountry is { } member
            ? new IntegrationTokenResult(grantTokens.Issue(issued.ClientId, member), (int)GrantTokenService.Lifetime.TotalSeconds, scopes)
            : new IntegrationTokenResult(tokens.Issue(SubjectPrefix + issued.ClientId, countryCode, Roles.Integration, scopes), (int)tokens.Lifetime.TotalSeconds, scopes);
    }

    /// <summary>Checked on every call with an integration token: still active and still calling from a listed network.</summary>
    public async Task<string?> RefusalAsync(string subject, IPAddress? from, CancellationToken cancellationToken)
    {
        if (!subject.StartsWith(SubjectPrefix, StringComparison.Ordinal))
        {
            return "not an integration client";
        }

        var clientId = subject[SubjectPrefix.Length..];
        var client = await unitOfWork.Session.Query<IntegrationClient>().SingleOrDefaultAsync(c => c.ClientId == clientId, cancellationToken);
        return Refusal(client, from, timeProvider.GetUtcNow());
    }

    /// <summary>Why a call with this client's token is refused now (ADR-039, ADR-055), or null.</summary>
    public static string? Refusal(IntegrationClient? client, IPAddress? from, DateTimeOffset now) =>
        client is null ? "unknown client"
        : client.Status != IntegrationClientStatus.Active ? $"client is {client.Status}"
        : !client.InWindow(now) ? "outside the client's access period"
        : !Allowed(client, from) ? $"address {(from is null ? "unknown" : Normalise(from))} is not in the client's networks"
        : null;

    public static bool Allowed(IntegrationClient client, IPAddress? from) => Allowed(AccessResolver.Parse(client.NetworksJson), from);

    public static bool Allowed(IReadOnlyList<string> networks, IPAddress? from) => from is not null && networks.Any(n => Contains(n, Normalise(from)));

    public static bool Contains(string network, IPAddress address)
    {
        if (IPAddress.TryParse(network, out var single))
        {
            return Normalise(single).Equals(address);
        }

        return IPNetwork.TryParse(network, out var range) && range.Contains(address);
    }

    /// <summary>Problems with one network entry: an address or a CIDR range, never everything.</summary>
    public static string? NetworkProblem(string network)
    {
        if (IPAddress.TryParse(network, out _))
        {
            return null;
        }

        if (!IPNetwork.TryParse(network, out var range))
        {
            return $"'{network}' is not an IP address or CIDR range";
        }

        var minimum = range.BaseAddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 8 : 32;
        return range.PrefixLength < minimum ? $"'{network}' is too wide (at least /{minimum})" : null;
    }

    public static IPAddress Normalise(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    /// <summary>Sends every member country's grant to the traveller service again, for a copy restored from an older backup.</summary>
    public async Task ResendGrantsAsync(CancellationToken cancellationToken)
    {
        foreach (var client in await unitOfWork.Session.Query<IntegrationClient>().Where(c => c.MemberCountry != null).ToListAsync(cancellationToken))
        {
            await TellHomeAsync(client, cancellationToken);
        }
    }

    private async Task GrantChangedAsync(IntegrationClient client, CancellationToken cancellationToken)
    {
        client.Revision++;
        await TellHomeAsync(client, cancellationToken);
    }

    private async Task TellHomeAsync(IntegrationClient client, CancellationToken cancellationToken)
    {
        if (client.MemberCountry is not { } member)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        await unitOfWork.Session.EnqueueAsync(Deployments.Home(countryCode), MessageTypes.CountryGrantChanged, MessagePurposes.CountryAccess, client.Id.ToString(),
            new CountryGrantChangedV1(member, client.ClientId, client.Status.ToString(), AccessResolver.Parse(client.ScopesJson), AccessResolver.Parse(client.NetworksJson), client.Revision, now), now, cancellationToken);
    }

    private async Task<(List<string> Scopes, List<string> Networks, List<string> Roles)> CheckAsync(IntegrationClientInput input, bool memberCountry, CancellationToken cancellationToken)
    {
        var roles = (input.Roles ?? []).Select(r => r.Trim()).Where(r => r.Length > 0).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (roles.Count > 0 && memberCountry)
        {
            throw ServiceProblemException.Invalid("roles", "a member country holds the exchange permissions only; roles are for outside systems");
        }

        if (roles.Count > 0)
        {
            var usable = (await SystemRolesAsync(cancellationToken)).Select(r => r.Code).ToHashSet(StringComparer.Ordinal);
            if (roles.FirstOrDefault(r => !usable.Contains(r)) is { } badRole)
            {
                throw ServiceProblemException.Invalid("roles", $"'{badRole}' is not an active role that gives an outside system any permission");
            }
        }

        if (input.AccessFrom is { } from && input.AccessUntil is { } until && until <= from)
        {
            throw ServiceProblemException.Invalid("accessUntil", "the end must be after the start");
        }

        var (scopes, networks) = Check(input, memberCountry, roles.Count > 0);
        return (scopes, networks, roles);
    }

    private static (List<string> Scopes, List<string> Networks) Check(IntegrationClientInput input, bool memberCountry, bool hasRoles)
    {
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 100 || input.Description is { Length: > 500 })
        {
            throw ServiceProblemException.Invalid("name", "name of 1 to 100 characters, description at most 500");
        }

        var scopes = (input.Scopes ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (scopes.Count == 0 && !hasRoles)
        {
            throw ServiceProblemException.Invalid("scopes", "choose at least one role or permission");
        }

        if (scopes.FirstOrDefault(s => !(memberCountry ? PermissionCatalogue.CountryAssignable(s) : PermissionCatalogue.IntegrationAssignable(s))) is { } bad)
        {
            throw ServiceProblemException.Invalid("scopes", $"'{bad}' cannot be given to {(memberCountry ? "a member country" : "an outside system")}");
        }

        var networks = (input.Networks ?? []).Select(n => n.Trim()).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (networks.Count is 0 or > MaxNetworks)
        {
            throw ServiceProblemException.Invalid("networks", $"list 1 to {MaxNetworks} addresses or CIDR ranges the client calls from");
        }

        if (networks.Select(NetworkProblem).FirstOrDefault(p => p is not null) is { } problem)
        {
            throw ServiceProblemException.Invalid("networks", problem);
        }

        return (scopes, networks);
    }

    private async Task<IntegrationClient> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await unitOfWork.Session.GetAsync<IntegrationClient>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("integration client");

    private Task AuditAsync(string actor, string action, IntegrationClient client, string? reason, CancellationToken cancellationToken, string outcome = AuditOutcomes.Succeeded) =>
        audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, action, outcome, countryCode, TargetType: nameof(IntegrationClient), TargetId: client.ClientId, Reason: reason), cancellationToken);

    private static string Hash(string secret) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    private static string Json(IReadOnlyList<string> values) => JsonSerializer.Serialize(values);

    private static IntegrationClientView ToView(IntegrationClient c) => new(
        c.Id, c.ClientId, c.MemberCountry, c.Name, c.Description, AccessResolver.Parse(c.ScopesJson), AccessResolver.Parse(c.NetworksJson), c.Status,
        c.CreatedBy, c.CreatedAt, c.ChangedBy, c.ApprovedBy, c.ApprovedAt, c.SecretRotatedAt, c.TotpKeyProtected is not null, c.TotpRotatedAt, c.LastUsedAt, c.LastUsedFrom,
        AccessResolver.Parse(c.RolesJson), c.AccessFrom, c.AccessUntil);
}
