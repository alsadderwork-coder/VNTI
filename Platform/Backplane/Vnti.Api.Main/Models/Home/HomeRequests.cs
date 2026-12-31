using Vnti.Core.Services.Messaging;

namespace Vnti.Api.Main.Models.Home;

public sealed record ConsentRequest(bool ConsentGiven, int? TermsVersion = null);

/// <summary>Renewal of an application: the country lines to renew; without any, every line that can be renewed.</summary>
public sealed record RenewApplicationRequest(bool ConsentGiven, IReadOnlyList<Guid>? Applications = null, int? TermsVersion = null);

public sealed record EmployerRequest(EmployerV1? Employer);

/// <summary>ADR-051 decision 6: null removes the address and phone.</summary>
public sealed record ContactRequest(ContactDetailsV1? Contact);

/// <param name="Nationality">ADR-063 (walkthrough item 2): alpha-3, chosen on the start page; checked before the account exists.</param>
/// <param name="DisplayName">ADR-096: the name as written in the passport; it fills the profile's name field.</param>
public sealed record RegisterRequest(string Email, string Password, string? DisplayName, string? Language = null, string? Nationality = null);

public sealed record LanguageRequest(string Language);

public sealed record VerifyEmailRequest(string Email, string Code);

public sealed record EmailRequest(string Email);

/// <param name="Remember">ADR-096: "Remember me": the sign-in lasts 30 days since its last use.</param>
public sealed record SignInRequest(string Email, string Password, bool Remember = false);

public sealed record RefreshRequest(string RefreshToken);

/// <summary>Face is required; fingerprint and iris are optional captures where the provider offers them (FR-BIO-002).</summary>
/// <param name="Mrz">ADR-063: the printed MRZ read on the phone when there is no chip read (lines separated by new lines).</param>
public sealed record VerifyIdentityRequest(string FaceToken, string? FingerprintToken = null, string? IrisToken = null, ChipDataInput? Chip = null, string? Mrz = null)
{
    public Vnti.Core.Services.Providers.ChipReadData? ChipData() => Chip?.Data();

    public IReadOnlyList<Vnti.Core.Services.Providers.BiometricCapture> AdditionalCaptures() =>
    [
        .. FingerprintToken is { Length: > 0 } f ? [new Vnti.Core.Services.Providers.BiometricCapture(Vnti.Core.Services.Providers.BiometricModalities.Fingerprint, f)] : Array.Empty<Vnti.Core.Services.Providers.BiometricCapture>(),
        .. IrisToken is { Length: > 0 } i ? [new Vnti.Core.Services.Providers.BiometricCapture(Vnti.Core.Services.Providers.BiometricModalities.Iris, i)] : Array.Empty<Vnti.Core.Services.Providers.BiometricCapture>(),
    ];
}

/// <summary>
/// EF.SOD and data groups (base64) read from the passport chip by the traveller app (ADR-027): DG1, and DG14/DG15 when
/// the chip has them, with the answers to the home service's authenticity challenge (ADR-063).
/// </summary>
public sealed record ChipDataInput(string Sod, Dictionary<int, string>? DataGroups, string? AuthenticityToken = null, string? ActiveAuthenticationSignature = null, string? ChipAuthenticationResponse = null)
{
    public Vnti.Core.Services.Providers.ChipReadData Data() => new(Sod, DataGroups ?? new Dictionary<int, string>(), AuthenticityToken, ActiveAuthenticationSignature, ChipAuthenticationResponse);
}

/// <summary>ADR-063: DG14 and DG15 (base64) from the chip, for the home service's authenticity challenge.</summary>
public sealed record ChipChallengeRequest(string? Dg14, string? Dg15);

/// <summary>The traveller's answer. O37: with the form's answers and one file per requested document.</summary>
public sealed record RespondRequest(Guid InformationRequestId, string? Response, IReadOnlyDictionary<string, string>? Answers = null, IReadOnlyList<Vnti.Infra.Services.Attachments.ReplyFile>? Files = null);

public sealed record ReconsiderationInput(string Grounds);

public sealed record DecideDataRequest(bool Approve, string Note);

public sealed record ResolveDuplicateRequest(bool Duplicate, string Reason);

public sealed record ImportTrustAnchorRequest(string IssuingCountry, string Certificate, string Source);

public sealed record WithdrawTrustAnchorRequest(string Reason);

public sealed record ImportCrlRequest(string Crl);
