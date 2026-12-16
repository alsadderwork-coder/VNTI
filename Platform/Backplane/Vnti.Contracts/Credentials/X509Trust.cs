using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Credentials;

/// <summary>
/// X.509 key resolution for JWS objects (HAIP 1.0 sections 4.5.1, 5 and 6.1.1): the signer's certificate
/// and any intermediates travel in the x5c header, leaf first, without the trust anchor; the anchor is
/// pinned by the relying party. The leaf must not be self-signed. The pilot and VNTI deployments use
/// ECDSA P-256 leaf keys (ES256, HAIP section 7).
/// </summary>
public static class X509Trust
{
    /// <summary>The certificates of a JWS x5c header (RFC 7515 section 4.1.6: standard base64 DER, leaf first).</summary>
    public static IReadOnlyList<X509Certificate2> ReadChain(string jws)
    {
        JsonWebToken token;
        try
        {
            token = new JsonWebToken(jws);
        }
        catch (ArgumentException)
        {
            throw new CredentialException("invalid_credential", "not a JWT");
        }

        if (!token.TryGetHeaderValue<JsonElement>("x5c", out var x5c) || x5c.ValueKind != JsonValueKind.Array || x5c.GetArrayLength() == 0)
        {
            throw new CredentialException("invalid_credential", "the x5c header is missing");
        }

        try
        {
            return x5c.EnumerateArray().Select(c => X509CertificateLoader.LoadCertificate(Convert.FromBase64String(c.GetString() ?? string.Empty))).ToList();
        }
        catch (Exception e) when (e is FormatException or CryptographicException)
        {
            throw new CredentialException("invalid_credential", "an x5c certificate cannot be read");
        }
    }

    /// <summary>True when the JWS header carries x5c.</summary>
    public static bool HasChain(string jws)
    {
        try
        {
            return new JsonWebToken(jws).TryGetHeaderValue<JsonElement>("x5c", out var x5c) && x5c.ValueKind == JsonValueKind.Array;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Builds the chain from the x5c certificates to one of the pinned roots at the given time and returns
    /// the leaf key. The leaf must be an end-entity certificate with digitalSignature, must not be
    /// self-signed, and must not be one of the roots; revocation is handled by short-lived leaves and the
    /// trust bundle's revocations, not by CRL fetching.
    /// </summary>
    public static ECDsaSecurityKey VerifyChain(IReadOnlyList<X509Certificate2> chain, IEnumerable<X509Certificate2> roots, DateTimeOffset now, string code = "invalid_credential")
    {
        ArgumentNullException.ThrowIfNull(chain);
        var anchors = roots.ToList();
        if (chain.Count == 0 || anchors.Count == 0)
        {
            throw new CredentialException(code, "no certificate or no trust anchor");
        }

        var leaf = chain[0];
        if (leaf.SubjectName.RawData.AsSpan().SequenceEqual(leaf.IssuerName.RawData) || anchors.Any(a => a.RawData.AsSpan().SequenceEqual(leaf.RawData)))
        {
            throw new CredentialException(code, "the signing certificate must not be self-signed or a trust anchor");
        }

        if (leaf.Extensions.OfType<X509BasicConstraintsExtension>().Any(b => b.CertificateAuthority))
        {
            throw new CredentialException(code, "the signing certificate is a CA certificate");
        }

        if (leaf.Extensions.OfType<X509KeyUsageExtension>().FirstOrDefault() is { } usage && !usage.KeyUsages.HasFlag(X509KeyUsageFlags.DigitalSignature))
        {
            throw new CredentialException(code, "the signing certificate is not for digital signatures");
        }

        using var builder = new X509Chain();
        builder.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        builder.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        builder.ChainPolicy.VerificationTime = now.UtcDateTime;
        builder.ChainPolicy.VerificationTimeIgnored = false;
        builder.ChainPolicy.CustomTrustStore.AddRange(anchors.ToArray());
        builder.ChainPolicy.ExtraStore.AddRange(chain.Skip(1).ToArray());
        if (!builder.Build(leaf))
        {
            var reasons = string.Join(", ", builder.ChainStatus.Select(s => s.Status));
            throw new CredentialException(code, $"the certificate chain does not lead to a trusted root ({reasons})");
        }

        var key = leaf.GetECDsaPublicKey() ?? throw new CredentialException(code, "the signing certificate does not hold an EC key");
        if (key.KeySize != 256)
        {
            throw new CredentialException(code, "the signing key must be P-256");
        }

        return new ECDsaSecurityKey(key);
    }

    /// <summary>
    /// The verified signing key of a JWS signed under x5c. When <paramref name="expectedSubjectUri"/> is given,
    /// the leaf must name it as a subject alternative name URI (an SD-JWT VC issuer or a verifier).
    /// </summary>
    public static ECDsaSecurityKey KeyFor(string jws, IEnumerable<X509Certificate2> roots, DateTimeOffset now, string? expectedSubjectUri = null, string code = "invalid_credential")
    {
        var chain = ReadChain(jws);
        var key = VerifyChain(chain, roots, now, code);
        if (expectedSubjectUri is not null && !SubjectUris(chain[0]).Contains(expectedSubjectUri, StringComparer.Ordinal))
        {
            throw new CredentialException(code, "the signing certificate is not issued to the expected issuer");
        }

        return key;
    }

    /// <summary>Subject alternative name URIs of a certificate.</summary>
    public static IReadOnlyList<string> SubjectUris(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        var uris = new List<string>();
        foreach (var extension in certificate.Extensions.OfType<X509SubjectAlternativeNameExtension>())
        {
            // GeneralNames ::= SEQUENCE OF GeneralName; uniformResourceIdentifier [6] IA5String (RFC 5280 4.2.1.6).
            var reader = new System.Formats.Asn1.AsnReader(extension.RawData, System.Formats.Asn1.AsnEncodingRules.DER).ReadSequence();
            var uriTag = new System.Formats.Asn1.Asn1Tag(System.Formats.Asn1.TagClass.ContextSpecific, 6);
            while (reader.HasData)
            {
                if (reader.PeekTag() == uriTag)
                {
                    uris.Add(reader.ReadCharacterString(System.Formats.Asn1.UniversalTagNumber.IA5String, uriTag).TrimEnd('/'));
                }
                else
                {
                    reader.ReadEncodedValue();
                }
            }
        }

        return uris;
    }

    /// <summary>The x5c header value for a chain (leaf first; never pass the trust anchor).</summary>
    public static string[] HeaderValue(IEnumerable<X509Certificate2> chain) => chain.Select(c => Convert.ToBase64String(c.RawData)).ToArray();

    /// <summary>x509_hash of OpenID4VP 1.0 section 5.9.3: base64url SHA-256 of the DER leaf certificate.</summary>
    public static string Hash(X509Certificate2 leaf) => Base64UrlEncoder.Encode(SHA256.HashData(leaf.RawData));

    /// <summary>Reads PEM certificates (a chain file or a set of roots).</summary>
    public static IReadOnlyList<X509Certificate2> ReadPem(string pem)
    {
        var certificates = new X509Certificate2Collection();
        certificates.ImportFromPem(pem);
        return [.. certificates];
    }
}

/// <summary>
/// Creates the certificates VNTI deployments need: a CA (country credential CA, operator wallet provider CA,
/// or a test attestation root) and end-entity signing certificates under it. Used by the trust tool, the
/// development setup and tests; production CAs are created on an offline machine (ADR-002, ADR-027).
/// </summary>
public static class CertificateFactory
{
    public static X509Certificate2 CreateRoot(ECDsa key, string commonName, DateTimeOffset notBefore, DateTimeOffset notAfter)
    {
        var request = new CertificateRequest($"CN={Escape(commonName)}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 1, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        return request.CreateSelfSigned(notBefore, notAfter);
    }

    /// <summary>An end-entity ES256 signing certificate; <paramref name="subjectUri"/> goes into the subject alternative name.</summary>
    public static X509Certificate2 CreateLeaf(X509Certificate2 issuer, ECDsa issuerKey, ECDsa subjectKey, string commonName, string? subjectUri, DateTimeOffset notBefore, DateTimeOffset notAfter)
    {
        ArgumentNullException.ThrowIfNull(issuer);
        var request = new CertificateRequest($"CN={Escape(commonName)}", subjectKey, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(issuer, true, false));
        if (subjectUri is not null)
        {
            var san = new SubjectAlternativeNameBuilder();
            san.AddUri(new Uri(subjectUri));
            request.CertificateExtensions.Add(san.Build());
        }

        var serial = RandomNumberGenerator.GetBytes(16);
        serial[0] &= 0x7F;
        var notAfterCapped = notAfter < issuer.NotAfter ? notAfter : new DateTimeOffset(issuer.NotAfter.ToUniversalTime());
        var generator = X509SignatureGenerator.CreateForECDsa(issuerKey);
        return request.Create(issuer.SubjectName, generator, notBefore, notAfterCapped, serial);
    }

    private static string Escape(string value) => value.Replace(",", "\\,", StringComparison.Ordinal).Replace("=", "\\=", StringComparison.Ordinal);
}

/// <summary>
/// How a relying party trusts an issuer: pinned X.509 roots (HAIP, ES256 with x5c) and, for credentials
/// signed before the move to X.509, the issuer's published keys. A JWS with x5c is only accepted through
/// the roots; one without x5c only through the keys.
/// </summary>
public sealed record IssuerTrust(IReadOnlyList<SecurityKey> Keys, IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2> Roots)
{
    public static IssuerTrust FromKeys(IEnumerable<SecurityKey> keys) => new([.. keys], []);

    public static IssuerTrust FromRoots(IEnumerable<System.Security.Cryptography.X509Certificates.X509Certificate2> roots, IEnumerable<SecurityKey>? legacyKeys = null) => new([.. legacyKeys ?? []], [.. roots]);

    /// <summary>The keys that may have signed this JWS. <paramref name="subjectUri"/> is checked against the leaf's SAN when x5c is used.</summary>
    public IReadOnlyList<SecurityKey> KeysFor(string jws, DateTimeOffset now, string? subjectUri, string code)
    {
        if (X509Trust.HasChain(jws))
        {
            if (Roots.Count == 0)
            {
                throw new CredentialException(code, "no trust anchor is configured for x5c");
            }

            return [X509Trust.KeyFor(jws, Roots, now, subjectUri, code)];
        }

        return Keys;
    }
}
