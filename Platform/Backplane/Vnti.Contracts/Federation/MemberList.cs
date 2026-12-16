using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Federation;

/// <summary>
/// A deployment's published member list (ADR-032 B): the signed trust entries and revocations it accepts, the
/// list itself signed with the publisher's federation key. Every entry keeps its own root signature, so a
/// publisher can pass entries on but cannot invent or change another country's keys; the receiver loads only
/// entries whose root it pinned itself.
/// </summary>
public sealed class MemberListPublisher(string deploymentId, SigningCredentials credentials, TrustRegistry registry, TimeProvider timeProvider)
{
    public string DeploymentId => deploymentId;

    public string Publish()
    {
        var (entries, revocations) = registry.SignedMaterial();
        var now = timeProvider.GetUtcNow();
        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
        {
            TokenType = FederationProtocol.MemberListType,
            Issuer = deploymentId,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = (now + FederationProtocol.MemberListLifetime).UtcDateTime,
            Claims = new Dictionary<string, object>
            {
                [FederationProtocol.Claims.DeploymentId] = deploymentId,
                [FederationProtocol.Claims.Entries] = entries.ToArray(),
                [FederationProtocol.Claims.Revocations] = revocations.ToArray(),
            },
            SigningCredentials = credentials,
        });
    }
}

/// <summary>Outcome of loading one publisher's list: rejected as a whole, or loaded with the reasons individual items were refused.</summary>
public sealed record MemberListLoad(bool Accepted, string? Rejection, int Entries, int Revocations, IReadOnlyList<string> Problems);

public static class MemberList
{
    /// <summary>
    /// Verifies a list from <paramref name="expectedPublisher"/> and loads what verifies into the registry. The publisher's
    /// own entry (root-signed) is loaded first so a peer seen for the first time can be checked; the list signature must
    /// then verify with the publisher's keys, otherwise nothing else from the list is loaded.
    /// </summary>
    public static async Task<MemberListLoad> LoadAsync(string signedList, string expectedPublisher, TrustRegistry registry, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(timeProvider);
        JsonWebToken unverified;
        try
        {
            unverified = new JsonWebToken(signedList);
        }
        catch (ArgumentException)
        {
            return Rejected("malformed list");
        }

        if (!unverified.TryGetPayloadValue<string>(FederationProtocol.Claims.DeploymentId, out var publisher) || publisher != expectedPublisher)
        {
            return Rejected($"list is not from '{expectedPublisher}'");
        }

        var entries = ReadStrings(unverified, FederationProtocol.Claims.Entries);
        var revocations = ReadStrings(unverified, FederationProtocol.Claims.Revocations);
        var problems = new List<string>();
        foreach (var own in entries.Where(e => DeploymentOf(e) == publisher))
        {
            if (await registry.AddSignedEntryAsync(own, publisher) is { } problem && !problem.Contains("older than", StringComparison.Ordinal))
            {
                problems.Add(problem);
            }
        }

        var keys = registry.KeysFor(publisher);
        if (keys.Count == 0)
        {
            return Rejected($"no trusted keys for '{publisher}' (is its country's root pinned?)");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(signedList, new TokenValidationParameters
        {
            ValidIssuer = publisher,
            ValidateAudience = false,
            ValidTypes = [FederationProtocol.MemberListType],
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            IssuerSigningKeys = keys,
            RequireExpirationTime = true,
            ClockSkew = FederationProtocol.ClockSkew,
            LifetimeValidator = (notBefore, expires, _, _) => expires is not null && now <= expires.Value + FederationProtocol.ClockSkew && (notBefore is null || now + FederationProtocol.ClockSkew >= notBefore.Value),
        });
        if (!result.IsValid)
        {
            return Rejected("list signature or lifetime is not valid");
        }

        foreach (var revocation in revocations)
        {
            if (await registry.AddSignedRevocationAsync(revocation) is { } problem)
            {
                problems.Add(problem);
            }
        }

        foreach (var entry in entries.Where(e => DeploymentOf(e) != publisher))
        {
            // An older copy than the one in force is normal (the publisher has not refreshed yet), not a problem.
            if (await registry.AddSignedEntryAsync(entry, publisher) is { } problem && !problem.Contains("older than", StringComparison.Ordinal))
            {
                problems.Add(problem);
            }
        }

        return new MemberListLoad(true, null, entries.Count, revocations.Count, problems);
    }

    private static MemberListLoad Rejected(string reason) => new(false, reason, 0, 0, []);

    private static string? DeploymentOf(string signedEntry)
    {
        try
        {
            return new JsonWebToken(signedEntry).TryGetPayloadValue<string>(FederationProtocol.Claims.DeploymentId, out var id) ? id : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static List<string> ReadStrings(JsonWebToken token, string claim) =>
        token.TryGetPayloadValue<JsonElement>(claim, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!).ToList()
            : [];
}
