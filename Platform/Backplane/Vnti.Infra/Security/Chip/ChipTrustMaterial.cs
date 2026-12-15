using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Vnti.Core.Services.Messaging;

namespace Vnti.Infra.Security.Chip;

public static class ChipTrustMaterial
{
    /// <summary>
    /// Builds verifier input from published trust material. Each CRL is verified again against its
    /// CSCA here, never trusted as stored or as received; an unverifiable CRL counts as no CRL.
    /// </summary>
    public static IReadOnlyList<CscaTrustMaterial> From(IEnumerable<ChipTrustAnchorV1> anchors)
    {
        var material = new List<CscaTrustMaterial>();
        foreach (var anchor in anchors)
        {
            var certificate = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(anchor.Certificate));
            CrlContent? crl = null;
            if (anchor.Crl is not null)
            {
                try
                {
                    crl = CrlReader.ReadAndVerify(Convert.FromBase64String(anchor.Crl), certificate);
                }
                catch (CryptographicException)
                {
                    crl = null;
                }
            }

            material.Add(new CscaTrustMaterial(certificate, (crl?.RevokedSerials ?? []).ToHashSet(StringComparer.Ordinal), crl?.NextUpdate));
        }

        return material;
    }
}
