using Vnti.Core.Services.Providers;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Cards;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Integration;

/// <summary>
/// The KYC provider registrations of this Home (FR-KYC-002, 007), bound from "Providers:Kyc". Routing
/// is by traveller nationality; a registration without nationalities is the default. The pilot
/// registers two simulated providers with different declared processing locations and assurance.
/// </summary>
public sealed class KycProviderRegistry
{
    public KycProviderRegistry(IEnumerable<ProviderRegistration> registrations)
    {
        Registrations = registrations.ToList();
        if (Registrations.Count == 0)
        {
            Registrations = PilotDefaults();
        }

        if (Registrations.Count(r => r.Nationalities.Count == 0) != 1)
        {
            throw new InvalidOperationException("Exactly one KYC provider registration must be the default (no nationalities).");
        }
    }

    public IReadOnlyList<ProviderRegistration> Registrations { get; }

    public ProviderRegistration For(string nationality) =>
        Registrations.FirstOrDefault(r => r.Nationalities.Contains(nationality, StringComparer.OrdinalIgnoreCase))
        ?? Registrations.Single(r => r.Nationalities.Count == 0);

    public static List<ProviderRegistration> PilotDefaults() =>
    [
        new()
        {
            Id = "sim-kyc-global",
            Name = "Simulated KYC provider (global)",
            ProcessingLocations = ["EU"],
            StorageLocations = ["EU"],
            RetentionDays = 30,
            Modalities = [BiometricModalities.Face, BiometricModalities.Fingerprint, BiometricModalities.Iris],
            Assurance = [new("FingerprintMatch", 1, "synthetic report, pilot only"), new("IrisMatch", 1, "synthetic report, pilot only"), new("Liveness", 2, "synthetic PAD test report (ISO/IEC 30107-3 style), pilot only"), new("InjectionDetection", 1, "synthetic injection test report, pilot only"), new("DocumentAuthenticity", 2, "synthetic report"), new("FaceMatch", 2, "synthetic NIST FRTE style report, pilot only"), new("ChipPassiveAuthentication", 2, "synthetic conformance report, pilot only")],
        },
        new()
        {
            Id = "sim-kyc-caribbean",
            Name = "Simulated KYC provider (Caribbean region)",
            ProcessingLocations = ["TT"],
            StorageLocations = ["TT"],
            RetentionDays = 7,
            Assurance = [new("Liveness", 2, "synthetic PAD test report, pilot only"), new("InjectionDetection", 2, "synthetic injection test report, pilot only"), new("DocumentAuthenticity", 2, "synthetic report"), new("FaceMatch", 2, "synthetic NIST FRTE style report, pilot only"), new("ChipPassiveAuthentication", 2, "synthetic conformance report, pilot only")],
            Nationalities = ["TTO", "JAM", "BRB", "GUY", "BHS", "HTI", "SUR", "BLZ"],
        },
    ];
}
