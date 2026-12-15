using System.Text.Json;
using System.Text.Json.Nodes;
using Vnti.Credentials;

namespace Vnti.Wallet.Core;

/// <summary>
/// An OpenID4VCI 1.0 credential offer (section 4.1) with the pre-authorised code grant. The offer is passed by
/// value (credential_offer) or by reference (credential_offer_uri, fetched by the client). A transaction code
/// (tx_code) is not supported: VNTI offers are delivered to the signed-in traveller, not by a second channel.
/// </summary>
public sealed record CredentialOffer(string CredentialIssuer, IReadOnlyList<string> CredentialConfigurationIds, string PreAuthorizedCode)
{
    /// <summary>Reads an offer from its link. Returns the reference URI instead when the offer is passed by reference.</summary>
    public static (CredentialOffer? Offer, string? OfferUri) ParseLink(string link)
    {
        if (!link.StartsWith(CredentialProtocol.CredentialOfferScheme, StringComparison.Ordinal) || link.IndexOf('?', StringComparison.Ordinal) is var q && q < 0)
        {
            throw new WalletException("invalid_offer", "not a credential offer link");
        }

        var query = link[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => p.Length > 1 ? Uri.UnescapeDataString(p[1]) : string.Empty, StringComparer.Ordinal);
        return (query.TryGetValue("credential_offer", out var byValue), query.TryGetValue("credential_offer_uri", out var byReference)) switch
        {
            (true, false) => (Parse(byValue!), null),
            (false, true) => (null, byReference),
            _ => throw new WalletException("invalid_offer", "exactly one of credential_offer and credential_offer_uri is required"),
        };
    }

    /// <summary>Reads the offer JSON object.</summary>
    public static CredentialOffer Parse(string json)
    {
        JsonObject offer;
        try
        {
            offer = JsonNode.Parse(json) as JsonObject ?? throw new WalletException("invalid_offer", "the offer is not a JSON object");
        }
        catch (JsonException)
        {
            throw new WalletException("invalid_offer", "the offer is not JSON");
        }

        var issuer = offer["credential_issuer"]?.GetValue<string>() ?? throw new WalletException("invalid_offer", "credential_issuer is missing");
        var ids = offer["credential_configuration_ids"] is JsonArray { Count: > 0 } list
            ? list.Select(i => i!.GetValue<string>()).ToList()
            : throw new WalletException("invalid_offer", "credential_configuration_ids is missing");
        if (offer["grants"]?[CredentialProtocol.PreAuthorizedCodeGrant] is not JsonObject grant || grant["pre-authorized_code"]?.GetValue<string>() is not { Length: > 0 } code)
        {
            throw new WalletException("unsupported_grant_type", "only the pre-authorised code grant is supported");
        }

        if (grant.ContainsKey("tx_code"))
        {
            throw new WalletException("unsupported_grant_type", "offers that need a transaction code are not supported");
        }

        return new CredentialOffer(issuer, ids, code);
    }
}
