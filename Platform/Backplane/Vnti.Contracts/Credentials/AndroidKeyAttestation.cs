using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;

namespace Vnti.Contracts.Credentials;

/// <summary>What a wallet provider accepts from an Android key attestation.</summary>
/// <param name="PackageNames">The wallet app's package names; one must be in the attestation application id.</param>
/// <param name="SigningCertificateDigests">Lower-case hex SHA-256 digests of the app signing certificates; when not empty, one must match.</param>
/// <param name="RequireVerifiedBoot">Require a locked bootloader and verified boot state Verified.</param>
public sealed record AndroidAttestationPolicy(IReadOnlyCollection<string> PackageNames, IReadOnlyCollection<string> SigningCertificateDigests, bool RequireVerifiedBoot);

/// <summary>A verified Android Keystore key: its public JWK, the key storage level VNTI derives from the security level, and boot state.</summary>
public sealed record AndroidAttestedKey(JsonObject PublicJwk, string Thumbprint, int SecurityLevel, string KeyStorage, bool DeviceLocked, int VerifiedBootState, string PackageName);

/// <summary>
/// Verifies Android Keystore key attestation (source.android.com, "Key and ID attestation"): the certificate chain
/// ends at a pinned root (Google's attestation roots in production), no certificate is on the revocation list,
/// the leaf carries the KeyDescription extension (OID 1.3.6.1.4.1.11129.2.1.17) with the expected challenge, the
/// key was generated in a TEE or StrongBox, the app is the wallet, and boot is verified when the policy says so.
/// </summary>
public static class AndroidKeyAttestation
{
    public const string ExtensionOid = "1.3.6.1.4.1.11129.2.1.17";
    public const int Software = 0;
    public const int TrustedEnvironment = 1;
    public const int StrongBox = 2;
    public const int VerifiedBoot = 0;
    public const string InvalidError = "invalid_key_attestation";

    private const int RootOfTrustTag = 704;
    private const int AttestationApplicationIdTag = 709;
    private const int OriginTag = 702;
    private const int OriginGenerated = 0;

    /// <summary>
    /// Key storage levels VNTI assigns (an assumption recorded in ADR-027, not a certification): StrongBox, a separate
    /// secure element, as iso_18045_high; the TEE as iso_18045_moderate; software keys are refused here.
    /// </summary>
    public static string KeyStorageFor(int securityLevel) => securityLevel switch
    {
        StrongBox => KeyAttestation.High,
        TrustedEnvironment => KeyAttestation.Moderate,
        _ => KeyAttestation.Software,
    };

    /// <summary>Verifies the chain (leaf first) and the leaf's attestation extension.</summary>
    /// <param name="isRevoked">Revocation check by certificate serial (lower-case hex, no leading zeros), from the attestation status list.</param>
    public static AndroidAttestedKey Verify(IReadOnlyList<X509Certificate2> chain, IEnumerable<X509Certificate2> roots, byte[] expectedChallenge, AndroidAttestationPolicy policy, Func<string, bool>? isRevoked = null)
    {
        ArgumentNullException.ThrowIfNull(chain);
        ArgumentNullException.ThrowIfNull(policy);
        if (chain.Count < 2)
        {
            throw new CredentialException(InvalidError, "an attestation chain needs the key certificate and its issuers");
        }

        var rootList = roots.ToList();
        using var x509 = new X509Chain();
        x509.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        x509.ChainPolicy.CustomTrustStore.AddRange(rootList.ToArray());
        x509.ChainPolicy.ExtraStore.AddRange(chain.Skip(1).ToArray());
        x509.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;

        // Attestation certificates carry validity periods that device clocks and factory provisioning make unreliable;
        // revocation goes through the status list instead (source.android.com, "Verify the attestation").
        x509.ChainPolicy.VerificationFlags = X509VerificationFlags.IgnoreNotTimeValid | X509VerificationFlags.IgnoreCtlNotTimeValid;
        if (!x509.Build(chain[0]))
        {
            throw new CredentialException(InvalidError, "the attestation chain does not lead to a pinned root");
        }

        var built = x509.ChainElements.Select(e => e.Certificate).ToList();
        if (!rootList.Any(r => r.RawData.AsSpan().SequenceEqual(built[^1].RawData)))
        {
            throw new CredentialException(InvalidError, "the attestation chain does not end at a pinned root");
        }

        if (isRevoked is not null && built.Any(c => isRevoked(SerialHex(c))))
        {
            throw new CredentialException(InvalidError, "a certificate in the attestation chain is revoked");
        }

        var leaf = chain[0];
        var extension = leaf.Extensions[ExtensionOid] ?? throw new CredentialException(InvalidError, "the key certificate has no attestation extension");
        var description = ReadKeyDescription(extension.RawData);
        if (!CryptographicOperations.FixedTimeEquals(description.Challenge, expectedChallenge))
        {
            throw new CredentialException(InvalidError, "the attestation challenge does not match");
        }

        var level = Math.Min(description.AttestationSecurityLevel, description.KeyMintSecurityLevel);
        if (level == Software)
        {
            throw new CredentialException(InvalidError, "the key is not protected by a TEE or StrongBox");
        }

        if (description.HardwareOrigin != OriginGenerated)
        {
            throw new CredentialException(InvalidError, "the key was not generated in the secure hardware");
        }

        var rootOfTrust = description.RootOfTrust ?? throw new CredentialException(InvalidError, "the attestation has no hardware root of trust");
        if (policy.RequireVerifiedBoot && (!rootOfTrust.DeviceLocked || rootOfTrust.VerifiedBootState != VerifiedBoot))
        {
            throw new CredentialException(InvalidError, "the device bootloader is unlocked or boot is not verified");
        }

        var application = description.Application ?? throw new CredentialException(InvalidError, "the attestation names no application");
        var package = application.PackageNames.FirstOrDefault(p => policy.PackageNames.Contains(p, StringComparer.Ordinal))
            ?? throw new CredentialException(InvalidError, "the key belongs to another application");
        if (policy.SigningCertificateDigests.Count > 0 && !application.SignatureDigests.Any(d => policy.SigningCertificateDigests.Contains(d, StringComparer.OrdinalIgnoreCase)))
        {
            throw new CredentialException(InvalidError, "the application is not signed with the wallet's signing certificate");
        }

        using var publicKey = leaf.GetECDsaPublicKey() ?? throw new CredentialException(InvalidError, "the attested key is not an EC key");
        if (publicKey.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value)
        {
            throw new CredentialException(InvalidError, "the attested key is not P-256");
        }

        var jwk = EcJwk.PublicJwk(publicKey);
        return new AndroidAttestedKey(jwk, EcJwk.Thumbprint(jwk), level, KeyStorageFor(level), rootOfTrust.DeviceLocked, rootOfTrust.VerifiedBootState, package);
    }

    /// <summary>Serial as the attestation status list writes it: lower-case hex without leading zeros.</summary>
    public static string SerialHex(X509Certificate2 certificate)
    {
        var value = new BigInteger(certificate.SerialNumberBytes.Span, isUnsigned: true, isBigEndian: true);
        return value.ToString("x", System.Globalization.CultureInfo.InvariantCulture).TrimStart('0') is { Length: > 0 } hex ? hex : "0";
    }

    /// <summary>Builds a KeyDescription extension value (DER). Used by tests and the simulated device; production keys come from Android.</summary>
    public static byte[] EncodeKeyDescription(int securityLevel, byte[] challenge, string packageName, byte[] signatureDigest, bool deviceLocked, int verifiedBootState, int attestationVersion = 300)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(attestationVersion);
            writer.WriteEnumeratedValue((SecurityLevelValue)securityLevel);
            writer.WriteInteger(attestationVersion);
            writer.WriteEnumeratedValue((SecurityLevelValue)securityLevel);
            writer.WriteOctetString(challenge);
            writer.WriteOctetString([]);

            // softwareEnforced: the attestation application id.
            using (writer.PushSequence())
            {
                var application = new AsnWriter(AsnEncodingRules.DER);
                using (application.PushSequence())
                {
                    using (application.PushSetOf())
                    {
                        using (application.PushSequence())
                        {
                            application.WriteOctetString(Encoding.UTF8.GetBytes(packageName));
                            application.WriteInteger(1);
                        }
                    }

                    using (application.PushSetOf())
                    {
                        application.WriteOctetString(signatureDigest);
                    }
                }

                using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, AttestationApplicationIdTag, true)))
                {
                    writer.WriteOctetString(application.Encode());
                }
            }

            // hardwareEnforced: origin and root of trust.
            using (writer.PushSequence())
            {
                using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, OriginTag, true)))
                {
                    writer.WriteInteger(OriginGenerated);
                }

                using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, RootOfTrustTag, true)))
                {
                    using (writer.PushSequence())
                    {
                        writer.WriteOctetString(new byte[32]);
                        writer.WriteBoolean(deviceLocked);
                        writer.WriteEnumeratedValue((BootStateValue)verifiedBootState);
                        writer.WriteOctetString(new byte[32]);
                    }
                }
            }
        }

        return writer.Encode();
    }

    private static KeyDescription ReadKeyDescription(byte[] der)
    {
        try
        {
            var reader = new AsnReader(der, AsnEncodingRules.BER);
            var sequence = reader.ReadSequence();
            sequence.ReadInteger();
            var attestationLevel = (int)sequence.ReadEnumeratedValue<SecurityLevelValue>();
            sequence.ReadInteger();
            var keyMintLevel = (int)sequence.ReadEnumeratedValue<SecurityLevelValue>();
            var challenge = sequence.ReadOctetString();
            sequence.ReadOctetString();
            var software = ReadAuthorizationList(sequence.ReadSequence());
            var hardware = ReadAuthorizationList(sequence.ReadSequence());

            // The application id is software-enforced on most devices; the root of trust and origin must be hardware-enforced.
            return new KeyDescription(attestationLevel, keyMintLevel, challenge, hardware.RootOfTrust, hardware.Origin, hardware.Application ?? software.Application);
        }
        catch (AsnContentException)
        {
            throw new CredentialException(InvalidError, "the attestation extension is malformed");
        }
    }

    private static AuthorizationList ReadAuthorizationList(AsnReader list)
    {
        RootOfTrust? rootOfTrust = null;
        ApplicationId? application = null;
        int? origin = null;
        while (list.HasData)
        {
            var tag = list.PeekTag();
            if (tag.TagClass != TagClass.ContextSpecific)
            {
                list.ReadEncodedValue();
                continue;
            }

            var inner = list.ReadSequence(tag);
            switch (tag.TagValue)
            {
                case RootOfTrustTag:
                    var root = inner.ReadSequence();
                    root.ReadOctetString();
                    var locked = root.ReadBoolean();
                    var state = (int)root.ReadEnumeratedValue<BootStateValue>();
                    rootOfTrust = new RootOfTrust(locked, state);
                    break;
                case AttestationApplicationIdTag:
                    application = ReadApplicationId(inner.ReadOctetString());
                    break;
                case OriginTag:
                    origin = (int)inner.ReadInteger();
                    break;
            }
        }

        return new AuthorizationList(rootOfTrust, application, origin);
    }

    private static ApplicationId ReadApplicationId(byte[] der)
    {
        var sequence = new AsnReader(der, AsnEncodingRules.BER).ReadSequence();
        var packages = sequence.ReadSetOf(skipSortOrderValidation: true);
        var names = new List<string>();
        while (packages.HasData)
        {
            var info = packages.ReadSequence();
            names.Add(Encoding.UTF8.GetString(info.ReadOctetString()));
        }

        var digests = new List<string>();
        var signatures = sequence.ReadSetOf(skipSortOrderValidation: true);
        while (signatures.HasData)
        {
            digests.Add(Convert.ToHexStringLower(signatures.ReadOctetString()));
        }

        return new ApplicationId(names, digests);
    }

    private enum SecurityLevelValue
    {
        Software = 0,
        TrustedEnvironment = 1,
        StrongBox = 2,
    }

    private enum BootStateValue
    {
        Verified = 0,
        SelfSigned = 1,
        Unverified = 2,
        Failed = 3,
    }

    private sealed record KeyDescription(int AttestationSecurityLevel, int KeyMintSecurityLevel, byte[] Challenge, RootOfTrust? RootOfTrust, int? HardwareOrigin, ApplicationId? Application);

    private sealed record AuthorizationList(RootOfTrust? RootOfTrust, ApplicationId? Application, int? Origin);

    private sealed record RootOfTrust(bool DeviceLocked, int VerifiedBootState);

    private sealed record ApplicationId(IReadOnlyList<string> PackageNames, IReadOnlyList<string> SignatureDigests);
}
