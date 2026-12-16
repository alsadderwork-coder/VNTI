using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.IdentityModel.Tokens;
using Vnti.Contracts.Credentials;

namespace Vnti.Infra.Security.Tokens;

/// <summary>
/// A node's ES256 credential signing key with the certificate chain its country credential CA issued
/// (ADR-027): leaf first, intermediates after, never the root. Signs SD-JWT VCs, the status list token
/// and OpenID4VP request objects with the chain in x5c (HAIP 1.0 sections 5 and 6.1.1).
/// </summary>
public sealed class IssuerCertificate
{
    public IssuerCertificate(ECDsa key, IReadOnlyList<X509Certificate2> chain)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (chain is not { Count: > 0 })
        {
            throw new InvalidOperationException("The credential certificate chain is empty.");
        }

        using var leafKey = chain[0].GetECDsaPublicKey() ?? throw new InvalidOperationException("The credential certificate does not hold an EC key.");
        if (!leafKey.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(key.ExportSubjectPublicKeyInfo()) || key.KeySize != 256)
        {
            throw new InvalidOperationException("The credential signing key must be P-256 and match the first certificate of the chain.");
        }

        Key = key;
        Chain = chain;
        SecurityKey = new ECDsaSecurityKey(key) { KeyId = X509Trust.Hash(chain[0]) };
        Header = new Dictionary<string, object> { ["x5c"] = X509Trust.HeaderValue(chain) };
    }

    public ECDsa Key { get; }

    /// <summary>The in-memory CA of an ephemeral certificate (Testing only); null for real deployments.</summary>
    public X509Certificate2? EphemeralAnchor { get; private init; }

    public IReadOnlyList<X509Certificate2> Chain { get; }

    public X509Certificate2 Leaf => Chain[0];

    public ECDsaSecurityKey SecurityKey { get; }

    public SigningCredentials Credentials => new(SecurityKey, SecurityAlgorithms.EcdsaSha256);

    /// <summary>JOSE header members to add: x5c.</summary>
    public IReadOnlyDictionary<string, object> Header { get; }

    public IDictionary<string, object> HeaderCopy() => new Dictionary<string, object>(Header);

    public static IssuerCertificate Load(string keyPemPath, string chainPemPath)
    {
        var key = ECDsa.Create();
        key.ImportFromPem(File.ReadAllText(keyPemPath));
        return new IssuerCertificate(key, X509Trust.ReadPem(File.ReadAllText(chainPemPath)));
    }

    /// <summary>For the Testing environment only: a throwaway CA and leaf held in memory.</summary>
    public static IssuerCertificate CreateEphemeral(string subjectUri, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        var now = timeProvider.GetUtcNow();
        using var caKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var root = CertificateFactory.CreateRoot(caKey, "VNTI ephemeral credential CA", now.AddMinutes(-5), now.AddYears(2));
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var leaf = CertificateFactory.CreateLeaf(root, caKey, key, "VNTI ephemeral credential issuer", subjectUri, now.AddMinutes(-5), now.AddYears(1));
        return new IssuerCertificate(key, [leaf]) { EphemeralAnchor = root };
    }
}

/// <summary>The pinned X.509 trust anchors of a country for a purpose (trust bundle certificate roots, ADR-027).</summary>
public interface ICertificateRoots
{
    IReadOnlyList<X509Certificate2> For(string authority, string purpose);

    /// <summary>Every pinned root for a purpose, whichever authority published it (wallet providers).</summary>
    IReadOnlyList<X509Certificate2> For(string purpose);
}

/// <summary>Purpose names of certificate roots; the same values as the trust bundle's (Vnti.Contracts.Federation.CertificatePurposes).</summary>
public static class CertificatePurposeNames
{
    public const string Credential = "credential";
    public const string WalletProvider = "wallet-provider";
}
