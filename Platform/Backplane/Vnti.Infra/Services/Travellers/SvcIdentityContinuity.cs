using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Infra.Integration;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Security;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Travellers;

/// <summary>A name or nationality change the traveller asks for with a new passport. Date of birth is not here: that is a correction.</summary>
/// <param name="FullName">ADR-083: the new name in one field, as written in the new passport, in place of its parts.</param>
public sealed record ContinuityRequestInput(string? GivenNames, string? Surname, string Nationality, string Reason, string? FullName = null);

public sealed record ContinuityView(Guid Id, ContinuityChange Change, ContinuityStatus Status, string Reason, DateTimeOffset CreatedAt, DateTimeOffset? ResolvedAt, string? DecisionNote);

/// <summary>What a reviewer sees: current and proposed details, the new document, the checks and (ADR-076) the photos of the last passed identity check.</summary>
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
    string? DecisionNote,
    IReadOnlyList<FacePhotoView>? Photos = null);

/// <summary>The result of the continuity checks on the first verification of a new document.</summary>
public sealed record ContinuityOutcome(ContinuityStatus Status, PersonalDetails? Applied);

/// <summary>
/// Identity continuity (FR-ID-011). Runs on the first verification of a new travel document on an active
/// profile, after the KYC checks: the home country's provider says from its own records whether the new passport
/// belongs to the holder of the previous one (ADR-030), the identity lookup finds other profiles with the details
/// the new passport shows, and the chip. Automatic when the KYC checks passed, the provider links the passports,
/// no other profile matches, and either nothing but the document changed or one of name or nationality changed
/// with a chip that passed Passive Authentication. Otherwise a reviewer decides and the profile is on hold. A case
/// is never merged with another profile here: other matches are shown to the reviewer.
/// </summary>
public sealed class SvcIdentityContinuity(UnitOfWork vault, SvcAudit vaultAudit, FieldProtector protector, HomeSettings home, TimeProvider timeProvider)
{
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

        if (input.GivenNames is null || string.IsNullOrWhiteSpace(input.Surname) || input.Nationality is not { Length: 3 })
        {
            throw ServiceProblemException.Invalid("details", "the name and a 3-letter nationality code (ICAO Doc 9303) are required");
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
    public async Task<ContinuityOutcome> EvaluateAsync(Traveller traveller, PersonalDetails current, TravelDocument document, bool? sameHolder, bool kycPassed, Func<PersonalDetails, string> identityLookup, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var now = timeProvider.GetUtcNow();
        var @case = await session.Query<IdentityContinuityCase>().Where(c => c.TravellerId == traveller.Id && c.DocumentId == document.Id && c.Status == ContinuityStatus.AwaitingVerification).FirstOrDefaultAsync(cancellationToken)
            ?? IdentityContinuityCase.Create(Guid.CreateVersion7(), traveller.Id, document.Id, ContinuityChange.Renewal, ContinuityStatus.AwaitingVerification, string.Empty, null, now);

        // ADR-030: the home country's provider links the new passport to the previous one from its own records; the
        // details the new passport must show are looked up among this service's other profiles (no face gallery).
        var target = (@case.ProposedProtected is { } p ? Read(p) : null) ?? current;
        var lookup = identityLookup(target);
        var others = await session.Query<Traveller>()
            .Where(t => t.Id != traveller.Id && t.IdentityLookup == lookup && t.Status != ProfileStatus.Incomplete)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);

        var findings = new List<string>
        {
            $"kyc: {(kycPassed ? "passed" : "not passed")}",
            sameHolder switch { true => "home country links the new passport to the previous holder: yes", false => "home country links the new passport to the previous holder: no", null => "home country links the new passport to the previous holder: not answered" },
            others.Count == 0 ? "other profiles with the same identity: none" : $"other profiles with the same identity: {string.Join(", ", others)}",
            $"chip: {document.ChipStatus}",
            $"change: {@case.Change}",
        };
        // ADR-079: nothing proves a passport without a chip but an officer looking at it.
        var automatic = kycPassed
            && !document.WithoutChip
            && sameHolder == true
            && others.Count == 0
            && (@case.Change == ContinuityChange.Renewal || (@case.Change is ContinuityChange.Name or ContinuityChange.Nationality && document.ChipStatus == ChipStatus.Verified));
        if (!automatic && @case.Change is ContinuityChange.Name or ContinuityChange.Nationality && document.ChipStatus != ChipStatus.Verified)
        {
            findings.Add("a single change resolves automatically only with a chip that passed Passive Authentication");
        }

        if (document.WithoutChip)
        {
            findings.Add("the new passport has no chip: compare the picture of its page with the details");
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
        var @case = await session.GetAsync<IdentityContinuityCase>(caseId, global::NHibernate.LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("continuity case");
        if (@case.Status != ContinuityStatus.Review)
        {
            throw ServiceProblemException.Conflict("decided", "this case is not waiting for review");
        }

        var traveller = await session.GetAsync<Traveller>(@case.TravellerId, global::NHibernate.LockMode.Upgrade, cancellationToken);
        var now = timeProvider.GetUtcNow();
        @case.Status = approve ? ContinuityStatus.Approved : ContinuityStatus.Rejected;
        @case.ResolvedBy = actor;
        @case.DecisionNote = note.Trim();
        @case.ResolvedAt = now;
        if (approve)
        {
            Apply(@case, traveller, currentOf(traveller));
            traveller.Status = ProfileStatus.Active;
            if (await session.GetAsync<TravelDocument>(@case.DocumentId, cancellationToken) is { WithoutChip: true } document)
            {
                await session.SaveAsync(SvcDocumentReview.OfficerCheck(document, home.Country, traveller.VettingBasis, now), cancellationToken);
            }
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
        traveller.RegisteredNationality = traveller.RegisteredNationality is null ? null : proposed.Nationality;
        traveller.UpdatedAt = timeProvider.GetUtcNow();
        return proposed;
    }

    private Task<IdentityContinuityCase?> OpenCaseAsync(Guid travellerId, CancellationToken cancellationToken) =>
        vault.Session.Query<IdentityContinuityCase>().Where(c => c.TravellerId == travellerId && (c.Status == ContinuityStatus.AwaitingVerification || c.Status == ContinuityStatus.Review)).FirstOrDefaultAsync(cancellationToken)!;

    private PersonalDetails Read(string protectedJson) => JsonSerializer.Deserialize<PersonalDetails>(protector.Unprotect(protectedJson), Json)!;

    private static ContinuityView ToView(IdentityContinuityCase c) => new(c.Id, c.Change, c.Status, c.Reason, c.CreatedAt, c.ResolvedAt, c.DecisionNote);
}
