using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Credentials;

/// <summary>An OpenID4VP authorization request as a wallet reads it from a QR code or link.</summary>
/// <param name="ResponseMode">direct_post, or direct_post.jwt with <paramref name="EncryptionJwk"/> and <paramref name="EncValues"/>.</param>
/// <param name="VerifierName">Who signed a request object: the certificate's subject URI or common name; null for an unsigned request.</param>
public sealed record PresentationRequest(
    string ClientId,
    string ResponseUri,
    string Nonce,
    string State,
    string CredentialQueryId,
    string Vct,
    IReadOnlyList<string> RequestedClaims,
    string ResponseMode = Openid4Vp.ResponseModeDirectPost,
    JsonObject? EncryptionJwk = null,
    IReadOnlyList<string>? EncValues = null,
    string? VerifierName = null);

/// <summary>
/// OpenID for Verifiable Presentations 1.0 (final, July 2025), the subset VNTI uses: a cross-device request
/// passed by value, Client Identifier Prefix <c>redirect_uri</c> (the request is unsigned and the client id is
/// the response URI), response mode <c>direct_post</c>, and a DCQL query for one SD-JWT VC. The Key Binding
/// JWT audience is the full client id including its prefix (section 5.9.1) and its nonce is the request nonce.
/// ADR-027 adds the HAIP 1.0 profile: a signed request object (JAR, typ oauth-authz-req+jwt) fetched by request_uri,
/// Client Identifier Prefix <c>x509_hash</c> (base64url SHA-256 of the leaf certificate in x5c), and response mode
/// <c>direct_post.jwt</c> with an ECDH-ES encrypted response in the <c>response</c> parameter.
/// The Digital Credentials API and mdoc are not here.
/// </summary>
public static class Openid4Vp
{
    public const string Scheme = "openid4vp://";
    public const string RedirectUriPrefix = "redirect_uri:";
    public const string ResponseTypeVpToken = "vp_token";
    public const string ResponseModeDirectPost = "direct_post";
    public const string ResponseModeDirectPostJwt = "direct_post.jwt";
    public const string X509HashPrefix = "x509_hash:";
    public const string RequestObjectType = "oauth-authz-req+jwt";
    public const string RequestObjectMediaType = "application/oauth-authz-req+jwt";
    public const string StaticAudience = "https://self-issued.me/v2";

    /// <summary>The client id under the x509_hash prefix for a verifier certificate.</summary>
    public static string X509HashClientId(X509Certificate2 leaf) => X509HashPrefix + X509Trust.Hash(leaf);

    /// <summary>Verifier: the signed request object (RFC 9101) for direct_post.jwt with an ephemeral encryption key.</summary>
    public static string SignRequestObject(string clientId, string responseUri, string nonce, string state, JsonObject dcqlQuery, JsonObject clientMetadata, DateTimeOffset now, TimeSpan lifetime, SigningCredentials credentials, IDictionary<string, object> x5cHeader)
    {
        var payload = new JsonObject
        {
            ["iss"] = clientId,
            ["aud"] = StaticAudience,
            ["client_id"] = clientId,
            ["response_type"] = ResponseTypeVpToken,
            ["response_mode"] = ResponseModeDirectPostJwt,
            ["response_uri"] = responseUri,
            ["nonce"] = nonce,
            ["state"] = state,
            ["dcql_query"] = dcqlQuery.DeepClone(),
            ["client_metadata"] = clientMetadata.DeepClone(),
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = (now + lifetime).ToUnixTimeSeconds(),
        };
        return SdJwt.Sign(payload, credentials, RequestObjectType, x5cHeader);
    }

    /// <summary>Verifier metadata for direct_post.jwt: the encryption key and the accepted content encryption values.</summary>
    public static JsonObject EncryptedClientMetadata(JsonObject encryptionJwk, IEnumerable<string> issuerAlgorithms, IEnumerable<string> keyBindingAlgorithms)
    {
        var metadata = ClientMetadata(issuerAlgorithms, keyBindingAlgorithms);
        metadata["jwks"] = new JsonObject { ["keys"] = new JsonArray(encryptionJwk.DeepClone()) };
        metadata["encrypted_response_enc_values_supported"] = new JsonArray(EcdhEsJwe.A128Gcm, EcdhEsJwe.A256Gcm);
        return metadata;
    }

    /// <summary>The QR content for a request by reference.</summary>
    public static string RequestUriLink(string clientId, string requestUri) =>
        $"{Scheme}?client_id={Uri.EscapeDataString(clientId)}&request_uri={Uri.EscapeDataString(requestUri)}";

    /// <summary>Wallet: reads a request by reference; null when the link carries the request by value.</summary>
    public static (string ClientId, string RequestUri)? ParseRequestReference(string uri)
    {
        var query = Query(uri);
        return query.TryGetValue("request_uri", out var requestUri) && query.TryGetValue("client_id", out var clientId) ? (clientId, requestUri) : null;
    }

    /// <summary>
    /// Wallet: verifies a request object under the x509_hash prefix: typ, ES256 signature by the x5c leaf, chain to a
    /// pinned root, the client id hash of that leaf (OpenID4VP 1.0 section 5.9.3), and lifetime; then reads it.
    /// </summary>
    public static async Task<PresentationRequest> ReadRequestObjectAsync(string requestObject, string expectedClientId, IEnumerable<X509Certificate2> roots, DateTimeOffset now)
    {
        if (!expectedClientId.StartsWith(X509HashPrefix, StringComparison.Ordinal))
        {
            throw new CredentialException("invalid_client", "only the x509_hash client identifier prefix is supported for signed requests");
        }

        var chain = X509Trust.ReadChain(requestObject);
        if (chain.Count == 0 || X509HashClientId(chain[0]) != expectedClientId)
        {
            throw new CredentialException("invalid_client", "the client id does not match the request object's certificate");
        }

        var key = X509Trust.KeyFor(requestObject, roots, now, null, "invalid_client");
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(requestObject, new TokenValidationParameters
        {
            IssuerSigningKey = key,
            ValidTypes = [RequestObjectType],
            ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
            ValidateIssuer = false,
            ValidateAudience = false,
            RequireExpirationTime = true,
            LifetimeValidator = (_, expires, _, _) => expires is not null && expires.Value > now.UtcDateTime,
        });
        if (!result.IsValid)
        {
            throw new CredentialException("invalid_request_object", "the request object signature, type or lifetime is not valid");
        }

        var claims = SdJwt.PayloadOf((JsonWebToken)result.SecurityToken);
        if (claims["client_id"]?.GetValue<string>() != expectedClientId)
        {
            throw new CredentialException("invalid_request_object", "the request object names another client");
        }

        var values = claims.ToDictionary(p => p.Key, p => p.Value is JsonValue v && v.TryGetValue<string>(out var text) ? text : p.Value?.ToJsonString() ?? string.Empty, StringComparer.Ordinal);
        var subject = (X509Trust.SubjectUris(chain[0]) is { Count: > 0 } uris ? uris[0] : null) ?? chain[0].GetNameInfo(X509NameType.SimpleName, false);
        return Read(values, signed: true) with { VerifierName = subject };
    }

    /// <summary>Wallet: the direct_post.jwt body: the encrypted authorisation response (vp_token or error, with state).</summary>
    public static string EncryptResponse(PresentationRequest request, JsonObject response)
    {
        var jwk = request.EncryptionJwk ?? throw new CredentialException("invalid_request", "the request has no encryption key");
        var enc = request.EncValues is { Count: > 0 } values ? (values.Contains(EcdhEsJwe.A256Gcm) ? EcdhEsJwe.A256Gcm : values[0]) : EcdhEsJwe.A128Gcm;
        response["state"] = request.State;
        return EcdhEsJwe.Encrypt(response.ToJsonString(), jwk, enc);
    }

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

    /// <summary>Wallet side: reads an unsigned request created by <see cref="AuthorizationRequestUri"/> and refuses anything else.</summary>
    public static PresentationRequest ParseAuthorizationRequest(string uri)
    {
        if (!uri.StartsWith(Scheme, StringComparison.Ordinal) || uri.IndexOf('?', StringComparison.Ordinal) < 0)
        {
            throw new CredentialException("invalid_request", "not an openid4vp request");
        }

        return Read(Query(uri), signed: false);
    }

    private static Dictionary<string, string> Query(string uri)
    {
        var q = uri.IndexOf('?', StringComparison.Ordinal);
        if (!uri.StartsWith(Scheme, StringComparison.Ordinal) || q < 0)
        {
            throw new CredentialException("invalid_request", "not an openid4vp request");
        }

        return uri[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => p.Length > 1 ? Uri.UnescapeDataString(p[1]) : string.Empty);
    }

    private static PresentationRequest Read(Dictionary<string, string> query, bool signed)
    {
        string Required(string name) => query.TryGetValue(name, out var v) && !string.IsNullOrEmpty(v) ? v : throw new CredentialException("invalid_request", $"{name} is missing");

        var clientId = Required("client_id");
        var responseUri = Required("response_uri");
        var responseMode = Required("response_mode");
        if (Required("response_type") != ResponseTypeVpToken || !(responseMode == ResponseModeDirectPost || (signed && responseMode == ResponseModeDirectPostJwt)))
        {
            throw new CredentialException("invalid_request", "only response_type vp_token with direct_post (or direct_post.jwt when signed) is supported");
        }

        if (!Uri.TryCreate(responseUri, UriKind.Absolute, out _) || (!signed && clientId != ClientIdFor(responseUri)))
        {
            throw new CredentialException("invalid_client", "under the redirect_uri prefix the client id must be the response URI");
        }

        JsonObject credential;
        JsonObject? metadata;
        try
        {
            credential = JsonNode.Parse(Required("dcql_query"))?["credentials"]?.AsArray() is { Count: 1 } list ? list[0]!.AsObject() : throw new CredentialException("invalid_request", "exactly one credential query is supported");
            metadata = query.TryGetValue("client_metadata", out var m) && m.Length > 0 ? JsonNode.Parse(m) as JsonObject : null;
        }
        catch (JsonException)
        {
            throw new CredentialException("invalid_request", "dcql_query or client_metadata is not JSON");
        }

        if (credential["format"]?.GetValue<string>() != CredentialProtocol.SdJwtVcFormat || credential["meta"]?["vct_values"]?.AsArray() is not { Count: > 0 } vcts)
        {
            throw new CredentialException("invalid_request", "only dc+sd-jwt with vct_values is supported");
        }

        JsonObject? encryptionJwk = null;
        IReadOnlyList<string>? encValues = null;
        if (responseMode == ResponseModeDirectPostJwt)
        {
            encryptionJwk = (metadata?["jwks"]?["keys"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(k => k["alg"]?.GetValue<string>() == EcdhEsJwe.Algorithm && k["crv"]?.GetValue<string>() == "P-256")
                ?? throw new CredentialException("invalid_request", "direct_post.jwt needs an ECDH-ES P-256 key in client_metadata");
            encValues = (metadata!["encrypted_response_enc_values_supported"] as JsonArray)?.Select(v => v!.GetValue<string>()).Where(v => v is EcdhEsJwe.A128Gcm or EcdhEsJwe.A256Gcm).ToList() ?? [EcdhEsJwe.A128Gcm];
            if (encValues.Count == 0)
            {
                throw new CredentialException("invalid_request", "no supported content encryption");
            }
        }

        var claims = credential["claims"]?.AsArray().Select(c => c?["path"]?.AsArray() is { Count: 1 } path ? path[0]!.GetValue<string>() : throw new CredentialException("invalid_request", "only top-level claim paths are supported")).ToList() ?? [];
        return new PresentationRequest(clientId, responseUri, Required("nonce"), Required("state"), credential["id"]!.GetValue<string>(), vcts[0]!.GetValue<string>(), claims, responseMode, encryptionJwk, encValues);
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
