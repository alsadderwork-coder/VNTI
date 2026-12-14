using Vnti.Core.Services.Assessments;

namespace Vnti.Core.Services.Providers;

// Ports to external providers (SRS 13). The pilot binds every port to the simulators; production
// binds certified providers. Results keep provenance (provider, reference) for evidence records.

public sealed record ScreeningRequest(string SubjectRef, string GivenNames, string Surname, DateOnly DateOfBirth, string Nationality);

/// <summary>Sanctions and watchlist screening inside the destination node (SRS v1.2 business activity).</summary>
public interface IScreeningProvider
{
    Task<CheckResult> ScreenAsync(ScreeningRequest request, CancellationToken cancellationToken);
}

public sealed record DocumentCheckRequest(string IssuingCountry, string DocumentType, string DocumentNumber);

/// <summary>Stolen and lost travel document check, routed through the destination's NCB (SRS v1.2).</summary>
public interface ISltdProvider
{
    Task<CheckResult> CheckAsync(DocumentCheckRequest request, CancellationToken cancellationToken);
}

public sealed record CheckoutRequest(Guid OrderId, decimal Amount, string Currency, string Description, Uri ReturnUrl, Uri WebhookUrl);

public sealed record Checkout(string CheckoutId, Uri CheckoutUrl);

/// <summary>Payment service provider: hosted checkout plus signed webhooks (FR-PAY).</summary>
public interface IPaymentProvider
{
    Task<Checkout> CreateCheckoutAsync(CheckoutRequest request, CancellationToken cancellationToken);
}

public sealed record IdentityVerificationRequest(
    string TravellerRef,
    string DocumentType,
    string IssuingCountry,
    string DocumentNumber,
    string GivenNames,
    string Surname,
    DateOnly DateOfBirth,
    string FaceToken);

public sealed record ProviderEvidence(string Kind, string Outcome, decimal? Confidence, string Reference);

public sealed record IdentityVerificationResult(string Provider, string ChipStatus, IReadOnlyList<ProviderEvidence> Evidence);

/// <summary>
/// KYC provider: document authenticity, chip Passive Authentication, liveness with injection and
/// deepfake detection (the provider's duty, SRS v1.2), and face match. Raw images stay with the provider.
/// </summary>
public interface IIdentityVerificationProvider
{
    Task<IdentityVerificationResult> VerifyAsync(IdentityVerificationRequest request, CancellationToken cancellationToken);
}

public sealed record DuplicateCandidate(Guid TravellerId, decimal Score);

/// <summary>Hub face deduplication gallery (ADR-022): 1:N search, then enrolment.</summary>
public interface IDeduplicationProvider
{
    Task<IReadOnlyList<DuplicateCandidate>> SearchAndEnrolAsync(Guid travellerId, string faceToken, CancellationToken cancellationToken);
}

/// <summary>Transactional e-mail and SMS.</summary>
public interface INotificationProvider
{
    Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken);
}
