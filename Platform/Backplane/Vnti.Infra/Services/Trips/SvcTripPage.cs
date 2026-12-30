using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Identity;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Movement;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Movement;

namespace Vnti.Infra.Services.Trips;

/// <summary>ADR-093: one trip on its own page: what an officer needs to clear it, and nothing else of the case.</summary>
/// <param name="Photos">The selfie of this trip and the photo it is compared with; opened one by one, each opening audited.</param>
/// <param name="RecordProblems">What this country's own record says now, asked again when the page is opened.</param>
/// <param name="Checks">The checks this trip ran, with the result the approval was given on.</param>
/// <param name="Earlier">Earlier and other trips of the same person here, with the officer's decision and the border entries.</param>
public sealed record TripPageView(
    TripCheckView Trip,
    string State,
    Guid ApplicationId,
    string ApplicationNumber,
    TripTraveller? Traveller,
    IReadOnlyList<TripPhoto> Photos,
    string? RiskLevel,
    TripApprovalView? Approval,
    ApprovalActionsView? ApprovalActions,
    IReadOnlyList<TripEntryRight> EntryRights,
    int EntriesUsed,
    int? MaxEntries,
    int MaxStayDays,
    IReadOnlyList<string> RecordProblems,
    IReadOnlyList<TripCheckLine> Checks,
    IReadOnlyList<TravelRecord> Travel,
    IReadOnlyList<EarlierTrip> Earlier,
    CaseClaimView Claim,
    Identity.StaffRef? DecidedBy,
    LocalText? Purpose = null);

/// <param name="PassportExpiresOn">Null when the approval was linked to a new passport: the home service told its number only.</param>
public sealed record TripTraveller(string FullName, string Nationality, DateOnly DateOfBirth, string PassportNumber, string IssuingCountry, DateOnly? PassportExpiresOn);

/// <param name="Kind">trip (the selfie of this trip), passport (the chip's photo) or live (the identity check's photo, when there is no chip photo).</param>
public sealed record TripPhoto(Guid Id, string Kind);

public sealed record TripApprovalView(Guid Id, string Number, AuthorisationStatus Status, DateTimeOffset IssuedAt, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, DateTimeOffset? SuspendedUntil, string? StatusReasonCode);

public sealed record TripEntryRight(string TypeCode, string Status, int? EntriesAllowed, int EntriesUsed, DateTimeOffset? ValidUntil, string? EvisaReference);

/// <param name="Before">The result when the case was approved; null when this check did not run then.</param>
public sealed record TripCheckLine(string CheckKind, string? Result, bool Completed, DateTimeOffset CompletedAt, string? Before);

public sealed record EarlierTrip(Guid? CheckId, DateOnly ArrivalDate, string? Carrier, string? ServiceNumber, string? State, Identity.StaffRef? DecidedBy, string? DecisionNote, IReadOnlyList<TravelRecord> Travel);

/// <summary>ADR-093: reads the page of one trip. Only for a case the person may see (ADR-095); every opening is audited.</summary>
public sealed class SvcTripPage(UnitOfWork unitOfWork, SvcAudit audit, SvcCaseStatus caseStatus, SvcCaseReview cases, SvcCaseTravel travel, SvcTripChecks trips, SvcAuthorisations authorisations,
    Identity.SvcStaffDirectory staff, Settings.CountrySettingsCache settings, TimeProvider timeProvider, CaseAccess access)
{
    public async Task<TripPageView> GetAsync(Guid checkId, string actor, string role, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var check = await session.GetAsync<TripCheck>(checkId, cancellationToken) ?? throw ServiceProblemException.NotFound("trip");
        var application = await session.GetAsync<DestinationApplication>(check.ApplicationId, cancellationToken) ?? throw ServiceProblemException.NotFound("trip");
        if (!access.MaySee(application.Nationality))
        {
            throw ServiceProblemException.NotFound("trip");
        }

        var zone = ((await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new Settings.CaseHandlingSettings()).Zone;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone).DateTime);
        var package = application.ContentRedactedAt is null ? caseStatus.ReadPackage(application) : null;
        var photos = await session.Query<CaseAttachment>().Where(a => a.ApplicationId == application.Id && a.RequirementCode.StartsWith("face:") && (a.ContentProtected != null || a.ContentKey != null))
            .Select(a => new { a.Id, a.RequirementCode }).ToListAsync(cancellationToken);
        var chipRead = Enum.TryParse<ChipStatus>(package?.Document.ChipStatus, out var chip) && FacePhotos.ChipWasRead(chip);
        TripPhoto? Photo(string code) => photos.Where(p => p.RequirementCode == code).Select(p => new TripPhoto(p.Id, FacePhotos.KindOf(code))).FirstOrDefault();
        var authorisation = await session.Query<Authorisation>().Where(a => a.ApplicationId == application.Id).OrderByDescending(a => a.IssuedAt).FirstOrDefaultAsync(cancellationToken);
        // The approval may be linked to a newer passport than the one applied with; its expiry is then not known here.
        var number = authorisation?.DocumentNumberProtected is { } linked ? caseStatus.Protector.Unprotect(linked) : package?.Document.Number;
        var rights = await session.Query<EntryRight>().Where(r => r.ApplicationId == application.Id).OrderByDescending(r => r.CreatedAt).Take(20).ToListAsync(cancellationToken);
        var product = await session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken);
        var others = await session.Query<TripCheck>().Where(c => c.ApplicationId == application.Id && c.Id != check.Id).OrderByDescending(c => c.ArrivalDate).Take(50).ToListAsync(cancellationToken);
        var journeys = await travel.ForCaseAsync(application.Id, cancellationToken);
        var names = await staff.NamesAsync([check.DecidedBy, .. others.Select(o => o.DecidedBy)], cancellationToken);
        var purposes = product is null ? null : ProductDefinition.Parse(product.DefinitionJson).Lookups?.GetValueOrDefault(SvcTrips.PurposeLookup);
        await audit.AppendAsync(session, new AuditEntry(actor, "trip.viewed", AuditOutcomes.Succeeded, TargetType: nameof(TripCheck), TargetId: check.Id.ToString(), Purpose: MessagePurposes.PreTravelCheck, CorrelationId: application.HomeDraftId.ToString()), cancellationToken);

        IReadOnlyList<TravelRecord> RecordsOf(Guid id) => journeys.Journeys.FirstOrDefault(j => j.CheckId == id)?.Records ?? [];
        Identity.StaffRef? Decider(TripCheck c) => c.DecidedBy is { } by ? names[by] : null;
        return new TripPageView(
            SvcTripChecks.View(check),
            TripClearanceStates.Of(check.Status, check.ArrivalDate, today, check.Reasons),
            application.Id,
            application.ApplicationNumber,
            package is null ? null : new TripTraveller($"{package.Applicant.GivenNames} {package.Applicant.Surname}".Trim(), application.Nationality, package.Applicant.DateOfBirth, number!, authorisation?.DocumentIssuingCountry ?? package.Document.IssuingCountry, number == package.Document.Number ? package.Document.ExpiresOn : null),
            [.. new[] { Photo(FacePhotos.Trip(check.Id)), (chipRead ? Photo(FacePhotos.Passport) : null) ?? Photo(FacePhotos.Live) }.OfType<TripPhoto>()],
            application.RiskLevel,
            authorisation is null ? null : new TripApprovalView(authorisation.Id, authorisation.AuthorisationNumber, authorisation.Status, authorisation.IssuedAt, authorisation.ValidFrom, authorisation.ValidUntil, authorisation.SuspendedUntil, authorisation.StatusReasonCode),
            authorisation is null ? null : await authorisations.ActionsAsync(authorisation, application.Nationality, actor, cancellationToken),
            [.. rights.Select(r => new TripEntryRight(r.TypeCode, r.Status, r.EntriesAllowed, r.EntriesUsed, r.ValidUntil, r.EvisaReference))],
            journeys.EntriesUsed,
            journeys.MaxEntries,
            product is null ? 0 : ProductDefinition.Parse(product.DefinitionJson).MaxStayDays,
            await trips.RecordProblemsAsync(application, check.ArrivalDate, cancellationToken, check.StayDays),
            await ChecksAsync(check, cancellationToken),
            RecordsOf(check.Id),
            [.. others.Select(o => new EarlierTrip(o.Id, o.ArrivalDate, o.Carrier, o.ServiceNumber, TripClearanceStates.Of(o.Status, o.ArrivalDate, today, o.Reasons), Decider(o), o.DecisionNote, RecordsOf(o.Id)))
                .Concat(journeys.Journeys.Where(j => j.CheckId is null).Select(j => new EarlierTrip(null, j.ArrivalDate, null, null, null, null, null, j.Records)))
                .OrderByDescending(e => e.ArrivalDate)],
            await cases.ClaimOfAsync(application, actor, role, cancellationToken),
            Decider(check),
            purposes?.FirstOrDefault(p => p.Code == check.Purpose)?.Label);
    }

    private async Task<IReadOnlyList<TripCheckLine>> ChecksAsync(TripCheck check, CancellationToken cancellationToken)
    {
        if (check.StartedAt is not { } since)
        {
            return [];
        }

        var until = check.CompletedAt ?? DateTimeOffset.MaxValue;
        var all = await unitOfWork.Session.Query<ExternalCheck>().Where(c => c.ApplicationId == check.ApplicationId).ToListAsync(cancellationToken);
        return [.. all.Where(c => c.CompletedAt >= since && c.CompletedAt <= until).GroupBy(c => c.CheckKind).Select(g => g.MaxBy(c => c.CompletedAt)!).OrderBy(c => c.CompletedAt)
            .Select(c => new TripCheckLine(c.CheckKind, c.ResultCode, c.Status == CheckStatus.Completed, c.CompletedAt, all.Where(b => b.CheckKind == c.CheckKind && b.CompletedAt < since).MaxBy(b => b.CompletedAt)?.ResultCode))];
    }
}
