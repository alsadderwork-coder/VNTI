using Vnti.Core.Services.Providers;

namespace Vnti.Infra.Settings;

/// <summary>
/// ADR-075: the real identity check of this country's traveller app, at <c>Home:IdentityCapture</c>. Without a
/// <see cref="ServiceUrl"/> the country has no real provider yet and the app cannot verify an identity.
/// </summary>
public sealed class IdentityCaptureOptions
{
    public const string Section = "Home:IdentityCapture";

    /// <summary>The address of the country's Regula Face API as a phone reaches it. Only its liveness endpoints may be published there.</summary>
    public string? ServiceUrl { get; set; }

    /// <summary>
    /// Whether captures of the simulator are accepted next to real ones. Unset: only while no real provider is
    /// configured. A demo sets it so its web portal and seeded travellers keep working; a real deployment never does.
    /// </summary>
    public bool? AcceptSimulatedCaptures { get; set; }

    /// <summary>
    /// Test stacks only (Ahmad, 25 December 2026): compares the selfie with the photo in the chip although the issuing
    /// country's signature was not proven, for instance because no revocation list is at hand. The chip keeps its real
    /// state and evidence. Off by default, and a host outside development refuses to start with it.
    /// </summary>
    public bool CompareUnverifiedChips { get; set; }

    public int RetentionDays { get; set; } = 1;

    /// <summary>What independent test reports show, per check (Liveness, FaceMatch). The operator declares them; none is assumed.</summary>
    public List<AssuranceEvidence> Assurance { get; set; } = [];

    public bool Enabled => !string.IsNullOrWhiteSpace(ServiceUrl);

    public bool AcceptsSimulated => AcceptSimulatedCaptures ?? !Enabled;

    /// <summary>The provider runs inside the country, so it processes and stores there (FR-KYC-002).</summary>
    public ProviderRegistration Registration(string country) => new()
    {
        Id = FaceCaptureToken.RegulaProvider,
        Name = "Regula Face SDK, hosted by the country",
        ProcessingLocations = [country],
        StorageLocations = [country],
        RetentionDays = RetentionDays,
        Assurance = Assurance,
    };

    /// <summary>Stops the deployment on a wrong address: https outside development, no path tricks. No unproven chips there either.</summary>
    /// <param name="development">Whether this is a development or test host.</param>
    public IdentityCaptureOptions Validated(bool development)
    {
        if (CompareUnverifiedChips && !development)
        {
            throw new InvalidOperationException($"{Section}:CompareUnverifiedChips is for test stacks only: remove it.");
        }

        if (Enabled && (!Uri.TryCreate(ServiceUrl, UriKind.Absolute, out var url)
            || !(url.Scheme == Uri.UriSchemeHttps || (development && url.Scheme == Uri.UriSchemeHttp))
            || url.UserInfo.Length > 0 || url.Query.Length > 0 || url.Fragment.Length > 0))
        {
            throw new InvalidOperationException($"{Section}:ServiceUrl must be an absolute https address{(development ? " (http is allowed in development)" : string.Empty)}.");
        }

        return this;
    }
}
