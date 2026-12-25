using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;

namespace Vnti.Infra.Security.Chip;

/// <summary>One approved CSCA with the revocation list imported for it.</summary>
public sealed record CscaTrustMaterial(X509Certificate2 Certificate, IReadOnlySet<string> RevokedSerials, DateTimeOffset? CrlNextUpdate);

public enum PassiveAuthenticationOutcome
{
    /// <summary>Signature, chain to an approved CSCA, revocation and every data group hash verified.</summary>
    Passed,

    /// <summary>The chip data was proven inconsistent or not genuine: a document failure.</summary>
    Failed,

    /// <summary>Could not be decided with the trust material held (no CSCA, no current CRL, unsupported algorithm). Not a failure.</summary>
    Inconclusive,
}

public sealed record PassiveAuthenticationResult(
    PassiveAuthenticationOutcome Outcome,
    string Reason,
    string? CscaThumbprint = null,
    string? DocumentSignerSerial = null,
    IReadOnlyList<int>? DataGroupsVerified = null,
    bool NumberDiffers = false);

/// <summary>
/// ePassport Passive Authentication performed by VNTI itself (FR-ID-015; ICAO Doc 9303 Part 11,
/// section 5.1): verify the Document Security Object signature with the Document Signer certificate,
/// build the Document Signer certificate chain to an approved CSCA from the trust store (FR-ID-016),
/// reject a revoked Document Signer, then compare each supplied data group with its hash in the
/// LDS Security Object. Active Authentication and Chip Authentication are separate outcomes and are
/// not covered here.
/// </summary>
public static class PassiveAuthenticator
{
    /// <summary>The tag around the content of EF.SOD on a chip (Doc 9303 Part 10): application class, constructed, 0x77.</summary>
    private const byte EfSodTag = 0x77;

    /// <summary>Critical extensions the check below understands: basic constraints, key usage and extended key usage.</summary>
    private static readonly string[] KnownExtensions = ["2.5.29.19", "2.5.29.15", "2.5.29.37"];

    /// <param name="sod">EF.SOD as the chip holds it, or the CMS SignedData inside it.</param>
    public static PassiveAuthenticationResult Verify(
        ReadOnlyMemory<byte> sod,
        IReadOnlyDictionary<int, byte[]> dataGroups,
        IReadOnlyList<CscaTrustMaterial> trustStore,
        DateTimeOffset at,
        string? expectedDocumentNumber = null)
    {
        var cms = new SignedCms();
        try
        {
            cms.Decode(SignedData(sod.Span));
        }
        catch (Exception e) when (e is CryptographicException or AsnContentException)
        {
            return Fail("the Document Security Object is not valid CMS SignedData");
        }

        if (cms.ContentInfo.ContentType.Value != LdsSecurityObject.ContentTypeOid)
        {
            return Fail($"the SOD content type {cms.ContentInfo.ContentType.Value} is not an LDS Security Object");
        }

        if (cms.SignerInfos.Count != 1)
        {
            return Fail($"the SOD has {cms.SignerInfos.Count} signers; exactly one is expected");
        }

        var signer = cms.SignerInfos[0];
        var documentSigner = signer.Certificate;
        if (documentSigner is null)
        {
            return new(PassiveAuthenticationOutcome.Inconclusive, "the Document Signer certificate is not in the SOD; it must be obtained from the PKD before verification");
        }

        var dsSerial = CrlReader.SerialHex(Convert.FromHexString(documentSigner.SerialNumber));
        try
        {
            signer.CheckSignature(verifySignatureOnly: true);
        }
        catch (CryptographicException)
        {
            return Fail("the SOD signature does not verify with the Document Signer certificate", dsSerial: dsSerial);
        }

        var candidates = trustStore.Where(t => t.Certificate.SubjectName.RawData.AsSpan().SequenceEqual(documentSigner.IssuerName.RawData)).ToList();
        if (candidates.Count == 0)
        {
            return new(PassiveAuthenticationOutcome.Inconclusive, $"no approved CSCA in the trust store for issuer '{documentSigner.Issuer}'", DocumentSignerSerial: dsSerial);
        }

        CscaTrustMaterial? anchor;
        string status;
        try
        {
            anchor = candidates.Exists(c => IssuerSignature.WritesOutCurve(c.Certificate)) || IssuerSignature.WritesOutCurve(documentSigner)
                ? IssuedBy(documentSigner, candidates, at, out status)
                : ChainTo(documentSigner, candidates, at, out status);
        }
        catch (NotSupportedException e)
        {
            return new(PassiveAuthenticationOutcome.Inconclusive, $"the Document Signer certificate cannot be verified: {e.Message}", DocumentSignerSerial: dsSerial);
        }

        if (anchor is null)
        {
            return Fail($"the Document Signer certificate does not chain to an approved CSCA ({status})", dsSerial: dsSerial);
        }

        var cscaThumbprint = Thumbprint(anchor.Certificate);
        if (anchor.RevokedSerials.Contains(dsSerial))
        {
            return Fail("the Document Signer certificate is revoked by the CSCA's CRL", cscaThumbprint, dsSerial);
        }

        if (anchor.CrlNextUpdate is null || anchor.CrlNextUpdate < at)
        {
            return new(PassiveAuthenticationOutcome.Inconclusive, "no current CRL is held for this CSCA, so revocation cannot be checked", cscaThumbprint, dsSerial);
        }

        LdsSecurityObject lds;
        try
        {
            lds = LdsSecurityObject.Decode(cms.ContentInfo.Content);
        }
        catch (AsnContentException)
        {
            return Fail("the LDS Security Object is malformed", cscaThumbprint, dsSerial);
        }

        var verified = new List<int>();
        foreach (var (number, content) in dataGroups.OrderBy(d => d.Key))
        {
            if (!lds.DataGroupHashes.TryGetValue(number, out var expected))
            {
                return Fail($"DG{number} has no hash in the SOD", cscaThumbprint, dsSerial);
            }

            var actual = LdsSecurityObject.Hash(lds.HashAlgorithmOid, content);
            if (actual is null)
            {
                return new(PassiveAuthenticationOutcome.Inconclusive, $"SOD hash algorithm {lds.HashAlgorithmOid} is not supported", cscaThumbprint, dsSerial);
            }

            if (!CryptographicOperations.FixedTimeEquals(actual, expected))
            {
                return Fail($"DG{number} does not match its hash in the SOD (altered or substituted data)", cscaThumbprint, dsSerial);
            }

            verified.Add(number);
        }

        if (!verified.Contains(1))
        {
            return new(PassiveAuthenticationOutcome.Inconclusive, "DG1 (MRZ) was not supplied, so the chip cannot be bound to the document", cscaThumbprint, dsSerial, verified);
        }

        // Binding: the chip must belong to the document the traveller declared.
        if (expectedDocumentNumber is not null)
        {
            var chipNumber = Dg1.DocumentNumber(dataGroups[1]);
            if (chipNumber is null)
            {
                return new(PassiveAuthenticationOutcome.Inconclusive, "DG1 does not hold a TD3 or TD1 MRZ, so the document number cannot be compared", cscaThumbprint, dsSerial, verified);
            }

            if (!string.Equals(chipNumber, expectedDocumentNumber.Trim().ToUpperInvariant(), StringComparison.Ordinal))
            {
                return Fail("the chip's document number does not match the declared document", cscaThumbprint, dsSerial) with { NumberDiffers = true };
            }
        }

        return new(PassiveAuthenticationOutcome.Passed, $"SOD signed by an approved CSCA chain; DG{string.Join(", DG", verified)} verified", cscaThumbprint, dsSerial, verified);
    }

    public static string Thumbprint(X509Certificate2 certificate) => Convert.ToHexString(SHA256.HashData(certificate.RawData));

    private static ReadOnlySpan<byte> SignedData(ReadOnlySpan<byte> sod)
    {
        if (sod is not [EfSodTag, ..])
        {
            return sod;
        }

        AsnDecoder.ReadEncodedValue(sod, AsnEncodingRules.BER, out var offset, out var length, out _);
        return sod.Slice(offset, length);
    }

    private static CscaTrustMaterial? ChainTo(X509Certificate2 documentSigner, List<CscaTrustMaterial> candidates, DateTimeOffset at, out string status)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationTime = at.UtcDateTime;
        foreach (var candidate in candidates)
        {
            chain.ChainPolicy.CustomTrustStore.Add(candidate.Certificate);
        }

        if (!chain.Build(documentSigner))
        {
            status = string.Join(", ", chain.ChainStatus.Select(s => s.Status));
            return null;
        }

        status = string.Empty;
        var root = chain.ChainElements[^1].Certificate;
        return candidates.Single(c => c.Certificate.RawData.AsSpan().SequenceEqual(root.RawData));
    }

    /// <summary>
    /// The same decision without the platform's chain, for certificates that write their curve out, which it refuses. A
    /// passport's chain has two certificates (Doc 9303 Part 12), and the key that verifies is the approved CSCA's own, never
    /// one the chip brought.
    /// </summary>
    private static CscaTrustMaterial? IssuedBy(X509Certificate2 documentSigner, List<CscaTrustMaterial> candidates, DateTimeOffset at, out string status)
    {
        status = string.Empty;
        if (documentSigner.Extensions.Any(e => e.Critical && !KnownExtensions.Contains(e.Oid?.Value)))
        {
            status = nameof(X509ChainStatusFlags.HasNotSupportedCriticalExtension);
            return null;
        }

        var issuer = candidates.Find(c => MaySign(c.Certificate) && IssuerSignature.Verify(documentSigner.RawData, c.Certificate, out _));
        if (issuer is null)
        {
            status = nameof(X509ChainStatusFlags.NotSignatureValid);
            return null;
        }

        if (!ValidAt(documentSigner, at) || !ValidAt(issuer.Certificate, at))
        {
            status = nameof(X509ChainStatusFlags.NotTimeValid);
            return null;
        }

        return issuer;
    }

    private static bool MaySign(X509Certificate2 csca) =>
        csca.Extensions.OfType<X509BasicConstraintsExtension>().Any(b => b.CertificateAuthority)
        && csca.Extensions.OfType<X509KeyUsageExtension>().All(u => u.KeyUsages.HasFlag(X509KeyUsageFlags.KeyCertSign));

    private static bool ValidAt(X509Certificate2 certificate, DateTimeOffset at) =>
        certificate.NotBefore.ToUniversalTime() <= at.UtcDateTime && at.UtcDateTime <= certificate.NotAfter.ToUniversalTime();

    private static PassiveAuthenticationResult Fail(string reason, string? cscaThumbprint = null, string? dsSerial = null) =>
        new(PassiveAuthenticationOutcome.Failed, reason, cscaThumbprint, dsSerial);
}
