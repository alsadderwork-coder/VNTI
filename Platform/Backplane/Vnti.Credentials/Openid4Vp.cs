using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vnti.Credentials;

/// <summary>An OpenID4VP authorization request as a wallet reads it from a QR code or link.</summary>
public sealed record PresentationRequest(string ClientId, string ResponseUri, string Nonce, string State, string CredentialQueryId, string Vct, IReadOnlyList<string> RequestedClaims);

/// <summary>
/// OpenID for Verifiable Presentations 1.0 (final, July 2025), the subset VNTI uses: a cross-device request
/// passed by value, Client Identifier Prefix <c>redirect_uri</c> (the request is unsigned and the client id is
/// the response URI), response mode <c>direct_post</c>, and a DCQL query for one SD-JWT VC. The Key Binding
/// JWT audience is the full client id including its prefix (section 5.9.1) and its nonce is the request nonce.
/// Signed requests (x509 prefixes, JAR), the Digital Credentials API, encrypted responses and mdoc are not here.
/// </summary>
public static class Openid4Vp
{
    public const string Scheme = "openid4vp://";
    public const string RedirectUriPrefix = "redirect_uri:";
    public const string ResponseTypeVpToken = "vp_token";
    public const string ResponseModeDirectPost = "direct_post";

    /// <summary>The client id under the redirect_uri prefix: the prefix followed by the response URI.</summary>
    public static string ClientIdFor(string responseUri) => RedirectUriPrefix + responseUri;

    /// <summary>A DCQL query for one SD-JWT VC of the given type. Each claim becomes a single-element path.</summary>
    public static JsonObject DcqlQuery(string credentialQueryId, string vct, IEnumerable<string> claims) => new()
    {
        ["credentials"] = new JsonArray(new JsonObject
        {
            ["id"] = credentialQueryId,
            ["format"] = CredentialProtocol.SdJwtVcFormat,
            ["meta"] = new JsonObject { ["vct_values"] = new JsonArray(vct) },
            ["claims"] = new JsonArray(claims.Select(c => (JsonNode)new JsonObject { ["path"] = new JsonArray(c) }).ToArray()),
        }),
    };

    /// <summary>Verifier metadata passed by value, as the redirect_uri prefix requires.</summary>
    public static JsonObject ClientMetadata(IEnumerable<string> issuerAlgorithms, IEnumerable<string> keyBindingAlgorithms) => new()
    {
        ["vp_formats_supported"] = new JsonObject
        {
            [CredentialProtocol.SdJwtVcFormat] = new JsonObject
            {
                ["sd-jwt_alg_values"] = new JsonArray(issuerAlgorithms.Select(a => (JsonNode)a).ToArray()),
                ["kb-jwt_alg_values"] = new JsonArray(keyBindingAlgorithms.Select(a => (JsonNode)a).ToArray()),
            },
        },
    };

    /// <summary>The authorization request URI a verifier shows as a QR code (all parameters by value).</summary>
    public static string AuthorizationRequestUri(string responseUri, string nonce, string state, JsonObject dcqlQuery, JsonObject clientMetadata)
    {
        var parameters = new (string Name, string Value)[]
        {
            ("client_id", ClientIdFor(responseUri)),
            ("response_type", ResponseTypeVpToken),
            ("response_mode", ResponseModeDirectPost),
            ("response_uri", responseUri),
            ("nonce", nonce),
            ("state", state),
            ("dcql_query", dcqlQuery.ToJsonString()),
            ("client_metadata", clientMetadata.ToJsonString()),
        };
        return Scheme + "?" + string.Join('&', parameters.Select(p => $"{p.Name}={Uri.EscapeDataString(p.Value)}"));
    }

    /// <summary>Wallet side: reads a request created by <see cref="AuthorizationRequestUri"/> and refuses anything else.</summary>
    public static PresentationRequest ParseAuthorizationRequest(string uri)
    {
        if (!uri.StartsWith(Scheme, StringComparison.Ordinal) || uri.IndexOf('?', StringComparison.Ordinal) is var q && q < 0)
        {
            throw new CredentialException("invalid_request", "not an openid4vp request");
        }

        var query = uri[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => p.Length > 1 ? Uri.UnescapeDataString(p[1]) : string.Empty);
        string Required(string name) => query.TryGetValue(name, out var v) && !string.IsNullOrEmpty(v) ? v : throw new CredentialException("invalid_request", $"{name} is missing");

        var clientId = Required("client_id");
        var responseUri = Required("response_uri");
        if (Required("response_type") != ResponseTypeVpToken || Required("response_mode") != ResponseModeDirectPost)
        {
            throw new CredentialException("invalid_request", "only response_type vp_token with direct_post is supported");
        }

        if (clientId != ClientIdFor(responseUri) || !Uri.TryCreate(responseUri, UriKind.Absolute, out _))
        {
            throw new CredentialException("invalid_client", "under the redirect_uri prefix the client id must be the response URI");
        }

        JsonObject credential;
        try
        {
            credential = JsonNode.Parse(Required("dcql_query"))?["credentials"]?.AsArray() is { Count: 1 } list ? list[0]!.AsObject() : throw new CredentialException("invalid_request", "exactly one credential query is supported");
        }
        catch (JsonException)
        {
            throw new CredentialException("invalid_request", "dcql_query is not JSON");
        }

        if (credential["format"]?.GetValue<string>() != CredentialProtocol.SdJwtVcFormat || credential["meta"]?["vct_values"]?.AsArray() is not { Count: > 0 } vcts)
        {
            throw new CredentialException("invalid_request", "only dc+sd-jwt with vct_values is supported");
        }

        var claims = credential["claims"]?.AsArray().Select(c => c?["path"]?.AsArray() is { Count: 1 } path ? path[0]!.GetValue<string>() : throw new CredentialException("invalid_request", "only top-level claim paths are supported")).ToList() ?? [];
        return new PresentationRequest(clientId, responseUri, Required("nonce"), Required("state"), credential["id"]!.GetValue<string>(), vcts[0]!.GetValue<string>(), claims);
    }

    /// <summary>The vp_token of a DCQL response: an object keyed by credential query id, each value an array of presentations.</summary>
    public static string VpToken(string credentialQueryId, string presentation) =>
        new JsonObject { [credentialQueryId] = new JsonArray(presentation) }.ToJsonString();

    /// <summary>Verifier side: the single presentation answering the given credential query.</summary>
    public static string ReadVpToken(string? vpToken, string credentialQueryId)
    {
        try
        {
            if (JsonNode.Parse(vpToken ?? string.Empty) is JsonObject token
                && token.Count == 1
                && token[credentialQueryId] is JsonArray { Count: 1 } presentations
                && presentations[0] is JsonValue value
                && value.TryGetValue<string>(out var presentation))
            {
                return presentation;
            }
        }
        catch (JsonException)
        {
        }

        throw new CredentialException("invalid_request", "vp_token must hold exactly one presentation for the requested credential");
    }
}
