using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Security;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Security.Tokens;
using Vnti.Infra.Services.Audit;

namespace Vnti.Infra.Services.Identity;

public sealed record IntegrationClientView(
    Guid Id,
    string ClientId,
    string Name,
    string? Description,
    IReadOnlyList<string> Scopes,
    IReadOnlyList<string> Networks,
    IntegrationClientStatus Status,
    string CreatedBy,
    DateTimeOffset CreatedAt,
    string? ApprovedBy,
    DateTimeOffset? ApprovedAt,
    DateTimeOffset? SecretRotatedAt,
    DateTimeOffset? LastUsedAt,
    string? LastUsedFrom);

public sealed record IntegrationClientInput(string Name, string? Description, IReadOnlyList<string> Scopes, IReadOnlyList<string> Networks);

/// <summary>The client and its secret, returned once at creation and at rotation; the secret is never stored or shown again.</summary>
public sealed record IntegrationClientSecret(IntegrationClientView Client, string Secret);

public sealed record IntegrationTokenResult(string AccessToken, int ExpiresInSeconds, IReadOnlyList<string> Scopes);

/// <summary>
/// Integration clients of this node (ADR-039, modelled on AMAN's integration clients): the secret is
/// random and kept as a SHA-256 hash, compared in constant time; a client works only from its listed networks; a
/// new client, and any change to its permissions or networks, needs a second administrator's approval; tokens carry
/// only the client's permissions. Every refusal is audited with the address it came from.
/// </summary>
public sealed class SvcIntegrationClients(UnitOfWork unitOfWork, SvcAudit audit, SvcAccessToken tokens, TimeProvider timeProvider, string countryCode)
{
    public const int MaxNetworks = 20;
    public const string SubjectPrefix = "client:";

    public async Task<IReadOnlyList<IntegrationClientView>> ListAsync(CancellationToken cancellationToken) =>
        (await unitOfWork.Session.Query<IntegrationClient>().OrderBy(c => c.Name).ToListAsync(cancellationToken)).Select(ToView).ToList();

    public async Task<IntegrationClientSecret> CreateAsync(IntegrationClientInput input, string actor, CancellationToken cancellationToken)
    {
        var (scopes, networks) = Check(input);
        var now = timeProvider.GetUtcNow();
        var secret = SvcAccountAuth.Base64UrlToken(32);
        var client = IntegrationClient.Create(Guid.CreateVersion7(), $"ic-{countryCode.ToLowerInvariant()}-{SvcAccountAuth.Base64UrlToken(9).ToLowerInvariant().Replace('_', 'x').Replace('-', 'y')}", input.Name.Trim(), input.Description?.Trim(), Hash(secret), Json(scopes), Json(networks), actor, now);
        client.SecretRotatedAt = now;
        await unitOfWork.Session.SaveAsync(client, cancellationToken);
        await AuditAsync(actor, "integration-client.created", client, $"scopes {string.Join(", ", scopes)}; networks {string.Join(", ", networks)}", cancellationToken);
        return new IntegrationClientSecret(ToView(client), secret);
    }

    /// <summary>Changes name, permissions or networks. A change to permissions or networks needs approval again.</summary>
    public async Task<IntegrationClientView> UpdateAsync(Guid id, IntegrationClientInput input, string actor, CancellationToken cancellationToken)
    {
        var (scopes, networks) = Check(input);
        var client = await GetAsync(id, cancellationToken);
        var widened = client.ScopesJson != Json(scopes) || client.NetworksJson != Json(networks);
        client.Name = input.Name.Trim();
        client.Description = input.Description?.Trim();
        client.ScopesJson = Json(scopes);
        client.NetworksJson = Json(networks);
        if (widened && client.Status == IntegrationClientStatus.Active)
        {
            client.Status = IntegrationClientStatus.Pending;
            client.ApprovedBy = null;
            client.ApprovedAt = null;
        }

        await AuditAsync(actor, "integration-client.updated", client, widened ? $"needs approval: scopes {string.Join(", ", scopes)}; networks {string.Join(", ", networks)}" : "name or description", cancellationToken);
        return ToView(client);
    }

    public async Task<IntegrationClientView> ApproveAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var client = await GetAsync(id, cancellationToken);
        if (client.Status != IntegrationClientStatus.Pending)
        {
            throw ServiceProblemException.Conflict("not-pending", "only a pending client is approved");
        }

        if (client.CreatedBy == actor)
        {
            await AuditAsync(actor, "integration-client.approved", client, "approver created the client", cancellationToken, AuditOutcomes.Denied);
            throw ServiceProblemException.Forbidden("dual-control", "a second administrator must approve the client");
        }

        client.Status = IntegrationClientStatus.Active;
        client.ApprovedBy = actor;
        client.ApprovedAt = timeProvider.GetUtcNow();
        await AuditAsync(actor, "integration-client.approved", client, null, cancellationToken);
        return ToView(client);
    }

    public async Task<IntegrationClientView> SuspendAsync(Guid id, string reason, string actor, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
        {
            throw ServiceProblemException.Invalid("reason", "record why, at most 500 characters");
        }

        var client = await GetAsync(id, cancellationToken);
        client.Status = IntegrationClientStatus.Suspended;
        await AuditAsync(actor, "integration-client.suspended", client, reason, cancellationToken);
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
        client.ApprovedBy = null;
        client.ApprovedAt = null;
        await AuditAsync(actor, "integration-client.reinstated", client, "awaits approval", cancellationToken);
        return ToView(client);
    }

    public async Task<IntegrationClientSecret> RotateSecretAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var client = await GetAsync(id, cancellationToken);
        var secret = SvcAccountAuth.Base64UrlToken(32);
        client.SecretHash = Hash(secret);
        client.SecretRotatedAt = timeProvider.GetUtcNow();
        await AuditAsync(actor, "integration-client.secret-rotated", client, null, cancellationToken);
        return new IntegrationClientSecret(ToView(client), secret);
    }

    /// <summary>Client credentials grant. The caller's address must be in the client's networks; failures say nothing about why.</summary>
    public async Task<IntegrationTokenResult?> TokenAsync(string clientId, string secret, IPAddress? from, CancellationToken cancellationToken)
    {
        var client = await unitOfWork.Session.Query<IntegrationClient>().SingleOrDefaultAsync(c => c.ClientId == clientId, cancellationToken);
        var address = from is null ? "unknown" : Normalise(from).ToString();
        string? refusal = client is null ? "unknown client"
            : !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(client.SecretHash), Encoding.ASCII.GetBytes(Hash(secret ?? string.Empty))) ? "wrong secret"
            : client.Status != IntegrationClientStatus.Active ? $"client is {client.Status}"
            : !Allowed(client, from) ? $"address {address} is not in the client's networks"
            : null;
        if (refusal is not null)
        {
            await audit.AppendAsync(unitOfWork.Session, new AuditEntry($"{SubjectPrefix}{clientId}", "integration-client.token", AuditOutcomes.Denied, countryCode, Roles.Integration, TargetType: nameof(IntegrationClient), TargetId: clientId, Reason: $"{refusal} (from {address})"), cancellationToken);
            return null;
        }

        var scopes = AccessResolver.Parse(client!.ScopesJson);
        client.LastUsedAt = timeProvider.GetUtcNow();
        client.LastUsedFrom = address;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry($"{SubjectPrefix}{clientId}", "integration-client.token", AuditOutcomes.Succeeded, countryCode, Roles.Integration, TargetType: nameof(IntegrationClient), TargetId: clientId, Reason: $"from {address}"), cancellationToken);
        return new IntegrationTokenResult(tokens.Issue(SubjectPrefix + client.ClientId, countryCode, Roles.Integration, scopes), (int)tokens.Lifetime.TotalSeconds, scopes);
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
        return client is null ? "unknown client"
            : client.Status != IntegrationClientStatus.Active ? $"client is {client.Status}"
            : !Allowed(client, from) ? $"address {(from is null ? "unknown" : Normalise(from))} is not in the client's networks"
            : null;
    }

    public static bool Allowed(IntegrationClient client, IPAddress? from) =>
        from is not null && AccessResolver.Parse(client.NetworksJson).Any(n => Contains(n, Normalise(from)));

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

    private static IPAddress Normalise(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    private static (List<string> Scopes, List<string> Networks) Check(IntegrationClientInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 100 || input.Description is { Length: > 500 })
        {
            throw ServiceProblemException.Invalid("name", "name of 1 to 100 characters, description at most 500");
        }

        var scopes = (input.Scopes ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (scopes.Count == 0)
        {
            throw ServiceProblemException.Invalid("scopes", "choose at least one permission");
        }

        if (scopes.FirstOrDefault(s => !PermissionCatalogue.IntegrationAssignable(s)) is { } bad)
        {
            throw ServiceProblemException.Invalid("scopes", $"'{bad}' cannot be given to an integration client");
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
        c.Id, c.ClientId, c.Name, c.Description, AccessResolver.Parse(c.ScopesJson), AccessResolver.Parse(c.NetworksJson), c.Status,
        c.CreatedBy, c.CreatedAt, c.ApprovedBy, c.ApprovedAt, c.SecretRotatedAt, c.LastUsedAt, c.LastUsedFrom);
}
