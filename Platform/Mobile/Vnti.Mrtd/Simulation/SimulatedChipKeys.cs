using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;

namespace Vnti.Mrtd.Simulation;

/// <summary>
/// Synthetic chip keys for the simulated chip: an ECDSA P-256 Active Authentication key (DG15, with the signature
/// algorithm in DG14) and an ECDH P-256 Chip Authentication key (DG14, explicit domain parameters, as many real
/// passports encode them). The issuer hashes DG14 and DG15 into EF.SOD, so Passive Authentication covers them.
/// </summary>
public sealed class SimulatedChipKeys : IDisposable
{
    private const string EcdsaPlainSha256 = "0.4.0.127.0.7.1.1.4.1.3";
    private readonly ECDsa activeAuthentication = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public SimulatedChipKeys(bool activeAuthentication = true, bool chipAuthentication = true, string chipAuthenticationProtocol = ChipAuthenticity.CaEcdhAes128)
    {
        HasActiveAuthentication = activeAuthentication;
        HasChipAuthentication = chipAuthentication;
        ChipAuthenticationProtocol = chipAuthenticationProtocol;
        Curve = StandardizedCurves.For(12)!;
        ChipAuthenticationPrivate = Curve.RandomScalar();
    }

    public bool HasActiveAuthentication { get; }

    public bool HasChipAuthentication { get; }

    public string ChipAuthenticationProtocol { get; }

    internal EcCurve Curve { get; }

    internal BigInteger ChipAuthenticationPrivate { get; }

    /// <summary>DG14: SecurityInfos for Chip Authentication and the Active Authentication signature algorithm.</summary>
    public byte[] Dg14()
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSetOf())
        {
            if (HasChipAuthentication)
            {
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(ChipAuthenticationProtocol);
                    writer.WriteInteger(1);
                }

                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(ChipAuthenticity.PkEcdh);
                    WriteExplicitKey(writer);
                }
            }

            if (HasActiveAuthentication)
            {
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(ChipAuthenticity.ActiveAuthenticationOid);
                    writer.WriteInteger(1);
                    writer.WriteObjectIdentifier(EcdsaPlainSha256);
                }
            }
        }

        return Tlv.Wrap(0x6E, writer.Encode());
    }

    /// <summary>DG15: the Active Authentication public key.</summary>
    public byte[] Dg15() => Tlv.Wrap(0x6F, activeAuthentication.ExportSubjectPublicKeyInfo());

    internal byte[] Sign(ReadOnlySpan<byte> challenge) => activeAuthentication.SignHash(SHA256.HashData(challenge));

    public void Dispose() => activeAuthentication.Dispose();

    private void WriteExplicitKey(AsnWriter writer)
    {
        var c = Curve;
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(ChipAuthenticity.PkEcdh);
                using (writer.PushSequence())
                {
                    writer.WriteInteger(1);
                    using (writer.PushSequence())
                    {
                        writer.WriteObjectIdentifier("1.2.840.10045.1.1");
                        writer.WriteInteger(c.P);
                    }

                    using (writer.PushSequence())
                    {
                        writer.WriteOctetString(c.Fixed(c.A));
                        writer.WriteOctetString(c.Fixed(c.B));
                    }

                    writer.WriteOctetString(c.Encode(c.G));
                    writer.WriteInteger(c.N);
                    writer.WriteInteger(c.Cofactor);
                }
            }

            writer.WriteBitString(c.Encode(c.Multiply(ChipAuthenticationPrivate, c.G)));
        }
    }
}
