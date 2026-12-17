using System.Net;
using Microsoft.AspNetCore.Http;
using Vnti.Contracts.Federation;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Identity;

namespace Vnti.Api.Common.Federation;

/// <param name="StatusCode">401 when the token itself is missing or no longer valid, so the sender gets a new one; 403 when the grant does not allow this.</param>
public sealed record GrantRefusal(int StatusCode, string Reason);

/// <summary>
/// Whether another member country may deliver this message now (ADR-047): a grant token of this country for the sender's
/// country, and a grant in force that covers the caller's address and the message type. Runs after the signature check.
/// A country's own node and traveller service need no grant between them.
/// </summary>
public sealed class CountryGrantCheck(GrantTokenService tokens, SvcCountryGrants grants, FederationOptions options, OwnCountry own)
{
    public async Task<GrantRefusal?> RefusalAsync(HttpContext http, string sender, string messageType, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(http);
        var country = Deployments.CountryOf(sender);
        if (!options.RequireCountryGrants || country is null || country == own.Code)
        {
            return null;
        }

        if (ExchangeRules.PermissionFor(messageType) is not { } permission)
        {
            return new GrantRefusal(StatusCodes.Status403Forbidden, $"no grant covers {messageType}");
        }

        if (http.Request.Headers[HttpFederationTransport.GrantHeader].ToString() is not { Length: > 0 } text)
        {
            return new GrantRefusal(StatusCodes.Status401Unauthorized, "no grant token");
        }

        var (token, problem) = await tokens.VerifyAsync(text);
        if (token is null || token.MemberCountry != country)
        {
            return new GrantRefusal(StatusCodes.Status401Unauthorized, problem ?? $"the grant token belongs to {token!.MemberCountry}");
        }

        var grant = await grants.FindAsync(country, cancellationToken);
        if (grant is null || grant.ClientId != token.ClientId)
        {
            return new GrantRefusal(StatusCodes.Status403Forbidden, $"{own.Code} has not granted {country} access");
        }

        if (grant.Status != IntegrationClientStatus.Active)
        {
            return new GrantRefusal(StatusCodes.Status403Forbidden, $"the grant is {(grant.Status == IntegrationClientStatus.Pending ? "waiting for approval" : "suspended")}");
        }

        if (!SvcIntegrationClients.Allowed(grant.Networks, http.Connection.RemoteIpAddress))
        {
            return new GrantRefusal(StatusCodes.Status403Forbidden, $"address {AddressOf(http.Connection.RemoteIpAddress)} is not in the grant's networks");
        }

        return grant.Permissions.Contains(permission, StringComparer.Ordinal)
            ? null
            : new GrantRefusal(StatusCodes.Status403Forbidden, $"the grant does not include {permission}");
    }

    public static string AddressOf(IPAddress? address) => address is null ? "unknown" : SvcIntegrationClients.Normalise(address).ToString();
}

/// <summary>The country this deployment belongs to, for code shared by a node and a traveller service.</summary>
public sealed record OwnCountry(string Code);
