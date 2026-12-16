using System.Text.Json;
using System.Text.Json.Nodes;
using Vnti.Contracts.Credentials;

namespace Vnti.Wallet.Core;

/// <summary>The transaction code an offer needs (OpenID4VCI 1.0 section 4.1.1), sent to the traveller by another channel.</summary>
public sealed record TxCodeRequirement(string InputMode, int? Length, string? Description);

/// <summary>
/// An OpenID4VCI 1.0 credential offer (section 4.1), passed by value (credential_offer) or by reference
/// (credential_offer_uri, fetched by the client). It carries a pre-authorised code, possibly with a transaction
/// code, and an issuer_state for the authorisation code grant; at least one grant (ADR-027).
/// </summary>
public sealed record CredentialOffer(string CredentialIssuer, IReadOnlyList<string> CredentialConfigurationIds, string? PreAuthorizedCode, TxCodeRequirement? TxCode = null, string? IssuerState = null, bool AuthorizationCodeGrant = false)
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
        var grants = offer["grants"] as JsonObject;
        string? code = null;
        TxCodeRequirement? txCode = null;
        if (grants?[CredentialProtocol.PreAuthorizedCodeGrant] is JsonObject preAuthorized)
        {
            code = preAuthorized["pre-authorized_code"]?.GetValue<string>() is { Length: > 0 } c ? c : throw new WalletException("invalid_offer", "pre-authorized_code is missing");
            if (preAuthorized["tx_code"] is JsonObject tx)
            {
                txCode = new TxCodeRequirement(tx["input_mode"]?.GetValue<string>() ?? "numeric", tx["length"]?.GetValue<int>(), tx["description"]?.GetValue<string>());
            }
        }

        var authorizationCode = grants?["authorization_code"] is JsonObject;
        var issuerState = grants?["authorization_code"]?["issuer_state"]?.GetValue<string>();

        // No grants: the wallet starts the authorisation code flow itself (section 4.1.1).
        return new CredentialOffer(issuer, ids, code, txCode, issuerState, authorizationCode || code is null);
    }
}
