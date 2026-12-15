using System.Globalization;
using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Audit;
using Vnti.Core.Domain.Travellers;
using Vnti.Core.Services;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Audit;
using Vnti.Infra.Persistence;
using Vnti.Infra.Security;

namespace Vnti.Infra.Services.Hub;

/// <summary>A name or nationality change the traveller asks for with a new passport. Date of birth is not here: that is a correction.</summary>
public sealed record ContinuityRequestInput(string GivenNames, string Surname, string Nationality, string Reason);

public sealed record ContinuityView(Guid Id, ContinuityChange Change, ContinuityStatus Status, string Reason, DateTimeOffset CreatedAt, DateTimeOffset? ResolvedAt, string? DecisionNote);

/// <summary>What a reviewer sees: current and proposed details, the new document, and the checks. No biometric data.</summary>
public sealed record ContinuityReviewView(
    Guid Id,
    Guid TravellerId,
    ContinuityChange Change,
    ContinuityStatus Status,
    string Reason,
    PersonalDetails? Current,
    PersonalDetails? Proposed,
    DocumentView? Document,
    IReadOnlyList<string> Findings,
    DateTimeOffset CreatedAt,
    string? ResolvedBy,
    string? DecisionNote);

/// <summary>The result of the continuity checks on the first verification of a new document.</summary>
public sealed record ContinuityOutcome(ContinuityStatus Status, PersonalDetails? Applied);

/// <summary>
/// Identity continuity (FR-ID-011). Runs on the first verification of a new travel document on an active
/// profile, after the KYC checks: 1:1 against the profile's own gallery enrolment, 1:N for other profiles,
/// and the chip. Automatic when the KYC checks passed, the face matches the profile's enrolment at or above
/// <see cref="SelfMatchThreshold"/>, no other profile matches, and either nothing but the document changed or
/// one of name or nationality changed with a chip that passed Passive Authentication. Otherwise a platform
/// reviewer decides and the profile is on hold. A case is never merged with another profile here: other
/// matches are shown to the reviewer, and the duplicate procedure (ADR-022) stays separate.
/// </summary>
public sealed class SvcIdentityContinuity(UnitOfWork vault, SvcAudit vaultAudit, FieldProtector protector, IDeduplicationProvider dedup, TimeProvider timeProvider)
{
    public const decimal SelfMatchThreshold = 0.90m;
    private const string Purpose = "identity-continuity";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Opens a change case for the active passport, which must not be verified yet.</summary>
    public async Task<ContinuityView> RequestAsync(Traveller traveller, PersonalDetails current, TravelDocument document, bool documentVerified, ContinuityRequestInput input, CancellationToken cancellationToken)
    {
        if (traveller.Status != ProfileStatus.Active)
        {
            throw ServiceProblemException.Conflict("not-active", "a change of name or nationality is asked for on an active profile; before that, update your details directly");
        }

        if (documentVerified)
        {
            throw ServiceProblemException.Conflict("document-verified", "add the new passport that shows the changed details first");
        }

        if (string.IsNullOrWhiteSpace(input.GivenNames) || string.IsNullOrWhiteSpace(input.Surname) || input.Nationality is not { Length: 3 })
        {
            throw ServiceProblemException.Invalid("details", "given names, surname and a 3-letter nationality code (ICAO Doc 9303) are required");
        }

        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 500)
        {
            throw ServiceProblemException.Invalid("reason", "a reason of up to 500 characters is required");
        }

        var proposed = new PersonalDetails(input.GivenNames.Trim().ToUpperInvariant(), input.Surname.Trim().ToUpperInvariant(), current.DateOfBirth, input.Nationality.ToUpperInvariant());
        var nameChanged = proposed.GivenNames != current.GivenNames || proposed.Surname != current.Surname;
        var nationalityChanged = proposed.Nationality != current.Nationality;
        var change = (nameChanged, nationalityChanged) switch
        {
            (true, true) => ContinuityChange.NameAndNationality,
            (true, false) => ContinuityChange.Name,
            (false, true) => ContinuityChange.Nationality,
            _ => throw ServiceProblemException.Invalid("unchanged", "nothing changes; a renewed passport needs no request, only verification"),
        };

        var session = vault.Session;
        if (await OpenCaseAsync(traveller.Id, cancellationToken) is not null)
        {
            throw ServiceProblemException.Conflict("open-case", "a continuity case is already open for your profile");
        }

        var now = timeProvider.GetUtcNow();
        var @case = IdentityContinuityCase.Create(Guid.CreateVersion7(), traveller.Id, document.Id, change, ContinuityStatus.AwaitingVerification, input.Reason.Trim(), protector.Protect(JsonSerializer.Serialize(proposed, Json)), now);
        await session.SaveAsync(@case, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(traveller.AccountId.ToString(), "continuity.requested", AuditOutcomes.Succeeded, TargetType: nameof(IdentityContinuityCase), TargetId: @case.Id.ToString(), Reason: change.ToString(), Purpose: Purpose), cancellationToken);
        return ToView(@case);
    }

    /// <summary>The change waiting for this document's verification: its proposed details are what the new passport must show.</summary>
    public async Task<PersonalDetails?> ProposedForAsync(Guid travellerId, Guid documentId, CancellationToken cancellationToken) =>
        await vault.Session.Query<IdentityContinuityCase>().Where(c => c.TravellerId == travellerId && c.DocumentId == documentId && c.Status == ContinuityStatus.AwaitingVerification).FirstOrDefaultAsync(cancellationToken) is { ProposedProtected: { } p }
            ? Read(p)
            : null;

    /// <summary>
    /// Runs the continuity checks after the KYC checks of a new document passed or failed. Applies the change when
    /// resolved automatically; puts the profile on hold for review otherwise.
    /// </summary>
    public async Task<ContinuityOutcome> EvaluateAsync(Traveller traveller, PersonalDetails current, TravelDocument document, string faceToken, bool kycPassed, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var now = timeProvider.GetUtcNow();
        var @case = await session.Query<IdentityContinuityCase>().Where(c => c.TravellerId == traveller.Id && c.DocumentId == document.Id && c.Status == ContinuityStatus.AwaitingVerification).FirstOrDefaultAsync(cancellationToken)
            ?? IdentityContinuityCase.Create(Guid.CreateVersion7(), traveller.Id, document.Id, ContinuityChange.Renewal, ContinuityStatus.AwaitingVerification, string.Empty, null, now);

        decimal? self;
        IReadOnlyList<DuplicateCandidate> others;
        try
        {
            self = await dedup.VerifyEnrolledAsync(traveller.Id, faceToken, cancellationToken);
            others = (await dedup.SearchAndEnrolAsync(traveller.Id, faceToken, cancellationToken)).Where(c => c.TravellerId != traveller.Id).ToList();
        }
        catch (Exception e) when (e is ProviderUnavailableException or HttpRequestException)
        {
            // Nothing is decided without the gallery; the traveller verifies again later.
            throw new ServiceProblemException(ProblemKind.Unavailable, "dedup-unavailable", "identity checks are unavailable right now; please try again later");
        }

        var findings = new List<string>
        {
            $"kyc: {(kycPassed ? "passed" : "not passed")}",
            self is { } score ? $"face against own enrolment: {score.ToString("0.00", CultureInfo.InvariantCulture)} (threshold {SelfMatchThreshold.ToString("0.00", CultureInfo.InvariantCulture)})" : "face against own enrolment: no enrolment",
            others.Count == 0 ? "other profiles matching: none" : $"other profiles matching: {string.Join(", ", others.Select(o => $"{o.TravellerId} ({o.Score.ToString("0.00", CultureInfo.InvariantCulture)})"))}",
            $"chip: {document.ChipStatus}",
            $"change: {@case.Change}",
        };
        var automatic = kycPassed
            && self >= SelfMatchThreshold
            && others.Count == 0
            && (@case.Change == ContinuityChange.Renewal || (@case.Change is ContinuityChange.Name or ContinuityChange.Nationality && document.ChipStatus == ChipStatus.Verified));
        if (!automatic && @case.Change is ContinuityChange.Name or ContinuityChange.Nationality && document.ChipStatus != ChipStatus.Verified)
        {
            findings.Add("a single change resolves automatically only with a chip that passed Passive Authentication");
        }

        if (@case.Change == ContinuityChange.NameAndNationality)
        {
            findings.Add("name and nationality changing together always needs review");
        }

        @case.Findings = string.Join('\n', findings);
        PersonalDetails? applied = null;
        if (automatic)
        {
            @case.Status = ContinuityStatus.Resolved;
            @case.ResolvedBy = "system";
            @case.ResolvedAt = now;
            applied = Apply(@case, traveller, current);
        }
        else
        {
            @case.Status = ContinuityStatus.Review;
            traveller.Status = ProfileStatus.ContinuityReview;
        }

        await session.SaveOrUpdateAsync(@case, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry("system", "continuity.evaluated", AuditOutcomes.Succeeded, TargetType: nameof(IdentityContinuityCase), TargetId: @case.Id.ToString(), Reason: $"{@case.Change} {@case.Status}", Purpose: Purpose), cancellationToken);
        return new ContinuityOutcome(@case.Status, applied);
    }

    public async Task<IReadOnlyList<ContinuityView>> ListAsync(Guid travellerId, CancellationToken cancellationToken) =>
        (await vault.Session.Query<IdentityContinuityCase>().Where(c => c.TravellerId == travellerId).OrderByDescending(c => c.CreatedAt).ToListAsync(cancellationToken)).Select(ToView).ToList();

    /// <summary>Withdraws a change that is still waiting for the new passport's verification.</summary>
    public async Task WithdrawAsync(Traveller traveller, CancellationToken cancellationToken)
    {
        var @case = await OpenCaseAsync(traveller.Id, cancellationToken);
        if (@case is not { Status: ContinuityStatus.AwaitingVerification })
        {
            throw ServiceProblemException.Conflict("not-withdrawable", "only a change still waiting for verification can be withdrawn");
        }

        @case.Status = ContinuityStatus.Withdrawn;
        @case.ResolvedAt = timeProvider.GetUtcNow();
        await vaultAudit.AppendAsync(vault.Session, new AuditEntry(traveller.AccountId.ToString(), "continuity.withdrawn", AuditOutcomes.Succeeded, TargetType: nameof(IdentityContinuityCase), TargetId: @case.Id.ToString(), Purpose: Purpose), cancellationToken);
    }

    public async Task<IReadOnlyList<IdentityContinuityCase>> ReviewCasesAsync(bool openOnly, CancellationToken cancellationToken)
    {
        var query = vault.Session.Query<IdentityContinuityCase>().Where(c => c.Status != ContinuityStatus.AwaitingVerification);
        if (openOnly)
        {
            query = query.Where(c => c.Status == ContinuityStatus.Review);
        }

        return await query.OrderBy(c => c.CreatedAt).Take(200).ToListAsync(cancellationToken);
    }

    public PersonalDetails? Proposed(IdentityContinuityCase @case) => @case.ProposedProtected is { } p ? Read(p) : null;

    /// <summary>A reviewer's decision. Approving applies the change and reactivates the profile; rejecting asks the traveller to correct it.</summary>
    public async Task DecideAsync(Guid caseId, bool approve, string note, string actor, Func<Traveller, PersonalDetails?> currentOf, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(note) || note.Length > 1000)
        {
            throw ServiceProblemException.Invalid("note", "a decision note of up to 1000 characters is required");
        }

        var session = vault.Session;
        var @case = await session.GetAsync<IdentityContinuityCase>(caseId, NHibernate.LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("continuity case");
        if (@case.Status != ContinuityStatus.Review)
        {
            throw ServiceProblemException.Conflict("decided", "this case is not waiting for review");
        }

        var traveller = await session.GetAsync<Traveller>(@case.TravellerId, NHibernate.LockMode.Upgrade, cancellationToken);
        var now = timeProvider.GetUtcNow();
        @case.Status = approve ? ContinuityStatus.Approved : ContinuityStatus.Rejected;
        @case.ResolvedBy = actor;
        @case.DecisionNote = note.Trim();
        @case.ResolvedAt = now;
        if (approve)
        {
            Apply(@case, traveller, currentOf(traveller));
            traveller.Status = ProfileStatus.Active;
        }
        else
        {
            // The new passport is not accepted as this person's: the traveller corrects the profile or contacts support.
            traveller.Status = ProfileStatus.CorrectionRequired;
        }

        traveller.UpdatedAt = now;
        await vaultAudit.AppendAsync(session, new AuditEntry(actor, "continuity.decided", AuditOutcomes.Succeeded, TargetType: nameof(IdentityContinuityCase), TargetId: @case.Id.ToString(), Reason: $"{@case.Change} {@case.Status}: {note.Trim()}", Purpose: Purpose), cancellationToken);
    }

    private PersonalDetails? Apply(IdentityContinuityCase @case, Traveller traveller, PersonalDetails? current)
    {
        if (@case.ProposedProtected is null || current is null)
        {
            return null;
        }

        var proposed = Read(@case.ProposedProtected);
        @case.BeforeProtected = protector.Protect(JsonSerializer.Serialize(current, Json));
        traveller.GivenNamesProtected = protector.Protect(proposed.GivenNames);
        traveller.SurnameProtected = protector.Protect(proposed.Surname);
        traveller.Nationality = proposed.Nationality;
        traveller.UpdatedAt = timeProvider.GetUtcNow();
        return proposed;
    }

    private Task<IdentityContinuityCase?> OpenCaseAsync(Guid travellerId, CancellationToken cancellationToken) =>
        vault.Session.Query<IdentityContinuityCase>().Where(c => c.TravellerId == travellerId && (c.Status == ContinuityStatus.AwaitingVerification || c.Status == ContinuityStatus.Review)).FirstOrDefaultAsync(cancellationToken)!;

    private PersonalDetails Read(string protectedJson) => JsonSerializer.Deserialize<PersonalDetails>(protector.Unprotect(protectedJson), Json)!;

    private static ContinuityView ToView(IdentityContinuityCase c) => new(c.Id, c.Change, c.Status, c.Reason, c.CreatedAt, c.ResolvedAt, c.DecisionNote);
}
