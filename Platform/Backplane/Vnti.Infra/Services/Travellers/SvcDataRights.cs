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
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;
using Vnti.Infra.Storage;

namespace Vnti.Infra.Services.Travellers;

public sealed record DataRequestInput(DataRequestKind Kind, string Reason, PersonalInput? Proposed);

public sealed record DataRequestView(Guid Id, DataRequestKind Kind, DataRequestStatus Status, string Reason, PersonalDetails? Proposed, DateTimeOffset CreatedAt, string? DecisionNote, DateTimeOffset? DecidedAt, DateTimeOffset? ErasureDueAt);

public sealed record DataRequestReview(Guid Id, Guid TravellerId, DataRequestKind Kind, DataRequestStatus Status, string Reason, PersonalDetails? Current, PersonalDetails? Proposed, DateTimeOffset CreatedAt, string? DecidedBy, string? DecisionNote);

public sealed record DisclosureView(string Destination, string Purpose, IReadOnlyList<string> Fields, DateTimeOffset GrantedAt, DateTimeOffset? WithdrawnAt);

public sealed record ExportDocument(string DocumentType, string IssuingCountry, string Number, DateOnly ExpiresOn, DocumentStatus Status, ChipStatus ChipStatus, DateTimeOffset AddedAt);

public sealed record DataExport(
    DateTimeOffset GeneratedAt,
    string Email,
    DateTimeOffset AccountCreatedAt,
    ProfileView Profile,
    IReadOnlyList<ExportDocument> Documents,
    IReadOnlyList<DisclosureView> Disclosures,
    IReadOnlyList<DraftView> Applications,
    IReadOnlyList<DataRequestView> Requests,
    IReadOnlyList<CrossBorderRouteView> CrossBorderRequests,
    string Notice,
    IReadOnlyList<FinancialDocumentView>? FinancialEvidence = null,
    IReadOnlyList<DisclosureLogEntry>? DisclosureLog = null);

/// <summary>A request between two countries about the traveller, as the home routed it (no released data).</summary>
public sealed record CrossBorderRouteView(string RequesterCountry, string SourceCountry, string Purpose, string LegalBasis, IReadOnlyList<string> Scope, DateTimeOffset RequestedAt, string? Outcome, DateTimeOffset? AnsweredAt);

public sealed class RetentionOptions
{
    /// <summary>Days between an approved deletion and erasure of the vault's personal data (time to raise objections or legal holds).</summary>
    public int DeletionHoldDays { get; set; } = 30;

    /// <summary>Days to keep dispatched outbox rows and processed inbox ids.</summary>
    public int MessagingDays { get; set; } = 30;
}

/// <summary>
/// Data subject rights over the home service vault (FR-AUD-007, FR-ID-013, FR-ID-014): self-service access
/// and export including the disclosure log, and correction, restriction and deletion requests that
/// a platform reviewer decides. Destination copies are governed by each destination's law and are
/// not changed from here; the export says so.
/// </summary>
public sealed class SvcDataRights(UnitOfWork vault, SvcAudit vaultAudit, SvcProfile profiles, SvcSubmissions submissions, SvcFinancialEvidence financialEvidence, SvcDisclosureLog disclosureLog, FieldProtector protector, RetentionOptions retention, TimeProvider timeProvider, DocumentContent documents)
{
    private const string Purpose = "data-subject-rights";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<DataExport> ExportAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var account = await session.GetAsync<UserAccount>(accountId, cancellationToken) ?? throw ServiceProblemException.NotFound("account");
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var documents = await session.Query<TravelDocument>().Where(d => d.TravellerId == traveller.Id).OrderBy(d => d.AddedAt).ToListAsync(cancellationToken);
        var consents = await session.Query<ConsentRecord>().Where(c => c.TravellerId == traveller.Id).OrderBy(c => c.GrantedAt).ToListAsync(cancellationToken);
        var requests = await ListAsync(accountId, cancellationToken);
        var routes = await session.Query<DataAccessRoute>().Where(r => r.TravellerId == traveller.Id).OrderBy(r => r.ForwardedAt).ToListAsync(cancellationToken);
        var export = new DataExport(
            timeProvider.GetUtcNow(),
            account.Email,
            account.CreatedAt,
            await profiles.GetAsync(accountId, cancellationToken),
            documents.Select(d => new ExportDocument(d.DocumentType, d.IssuingCountry, profiles.DecryptNumber(d), d.ExpiresOn, d.Status, d.ChipStatus, d.AddedAt)).ToList(),
            consents.Select(c => new DisclosureView(c.Destination, c.Purpose, c.DisclosedFields.Split(',', StringSplitOptions.RemoveEmptyEntries), c.GrantedAt, c.WithdrawnAt)).ToList(),
            await submissions.ListAsync(accountId, cancellationToken),
            requests,
            routes.Select(r => new CrossBorderRouteView(r.RequesterCountry, r.SourceCountry, r.Purpose, r.LegalBasis, r.Scope.Split(',', StringSplitOptions.RemoveEmptyEntries), r.ForwardedAt, r.Outcome, r.RespondedAt)).ToList(),
            "This export holds what the VNTI Home keeps about you. Each destination holds its own application records under its own law; ask that destination for them.",
            await financialEvidence.ListAsync(accountId, cancellationToken),
            await disclosureLog.ListAsync(accountId, cancellationToken));
        await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "data-subject.exported", AuditOutcomes.Succeeded, TargetType: nameof(Traveller), TargetId: traveller.Id.ToString(), Purpose: Purpose), cancellationToken);
        return export;
    }

    public async Task<IReadOnlyList<DataRequestView>> ListAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var rows = await vault.Session.Query<DataSubjectRequest>().Where(r => r.TravellerId == traveller.Id).OrderByDescending(r => r.CreatedAt).ToListAsync(cancellationToken);
        return rows.Select(r => new DataRequestView(r.Id, r.Kind, r.Status, r.Reason, Read(r.ProposedProtected), r.CreatedAt, r.DecisionNote, r.DecidedAt, r.ErasureDueAt)).ToList();
    }

    public async Task<DataRequestView> CreateAsync(Guid accountId, DataRequestInput input, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 2000)
        {
            throw ServiceProblemException.Invalid("reason", "a reason of up to 2000 characters is required");
        }

        var session = vault.Session;
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        string? proposed = null;
        PersonalDetails? corrected = null;
        if (input.Kind == DataRequestKind.Correction)
        {
            var current = profiles.ReadPersonal(traveller);
            var p = input.Proposed is null ? null : SvcProfile.Named(input.Proposed, current);
            if (p is null || string.IsNullOrWhiteSpace(p.Surname) || p.Nationality is not { Length: 3 })
            {
                throw ServiceProblemException.Invalid("details", "the corrected name, date of birth and 3-letter nationality are required");
            }

            if (current is null)
            {
                throw ServiceProblemException.Conflict("no-details", "add your details first; a correction changes verified details");
            }

            corrected = Normalise(p);
            proposed = protector.Protect(JsonSerializer.Serialize(corrected, Json));
        }

        if (await session.Query<DataSubjectRequest>().AnyAsync(r => r.TravellerId == traveller.Id && r.Kind == input.Kind && r.Status == DataRequestStatus.Open, cancellationToken))
        {
            throw ServiceProblemException.Conflict("open", "a request of this kind is already open");
        }

        var request = DataSubjectRequest.Create(Guid.CreateVersion7(), traveller.Id, input.Kind, input.Reason.Trim(), proposed, timeProvider.GetUtcNow());
        await session.SaveAsync(request, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "data-subject.requested", AuditOutcomes.Succeeded, TargetType: nameof(DataSubjectRequest), TargetId: request.Id.ToString(), Reason: input.Kind.ToString(), Purpose: Purpose), cancellationToken);
        return new DataRequestView(request.Id, request.Kind, request.Status, request.Reason, corrected, request.CreatedAt, null, null, null);
    }

    public async Task<IReadOnlyList<DataRequestReview>> ReviewListAsync(bool openOnly, string actor, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var query = session.Query<DataSubjectRequest>();
        if (openOnly)
        {
            query = query.Where(r => r.Status == DataRequestStatus.Open);
        }

        var rows = await query.OrderBy(r => r.CreatedAt).Take(100).ToListAsync(cancellationToken);
        var ids = rows.Select(r => r.TravellerId).Distinct().ToList();
        var travellers = (await session.Query<Traveller>().Where(t => ids.Contains(t.Id)).ToListAsync(cancellationToken)).ToDictionary(t => t.Id);
        await vaultAudit.AppendAsync(session, new AuditEntry(actor, "data-subject.requests-listed", AuditOutcomes.Succeeded, Purpose: Purpose), cancellationToken);
        return rows.Select(r => new DataRequestReview(r.Id, r.TravellerId, r.Kind, r.Status, r.Reason, profiles.ReadPersonal(travellers[r.TravellerId]), Read(r.ProposedProtected), r.CreatedAt, r.DecidedBy, r.DecisionNote)).ToList();
    }

    public async Task DecideAsync(Guid requestId, bool approve, string note, string actor, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(note))
        {
            throw ServiceProblemException.Invalid("note", "a decision note is required");
        }

        var session = vault.Session;
        var request = await session.GetAsync<DataSubjectRequest>(requestId, global::NHibernate.LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("request");
        if (request.Status != DataRequestStatus.Open)
        {
            throw ServiceProblemException.Conflict("decided", "this request is already decided");
        }

        var now = timeProvider.GetUtcNow();
        request.Status = approve ? DataRequestStatus.Approved : DataRequestStatus.Rejected;
        request.DecidedBy = actor;
        request.DecisionNote = note.Trim();
        request.DecidedAt = now;
        var traveller = await session.GetAsync<Traveller>(request.TravellerId, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (approve)
        {
            switch (request.Kind)
            {
                case DataRequestKind.Correction:
                    var before = profiles.ReadPersonal(traveller);
                    var after = Read(request.ProposedProtected)!;
                    request.BeforeProtected = protector.Protect(JsonSerializer.Serialize(before, Json));
                    request.AfterProtected = request.ProposedProtected;
                    traveller.GivenNamesProtected = protector.Protect(after.GivenNames);
                    traveller.SurnameProtected = protector.Protect(after.Surname);
                    traveller.DateOfBirthProtected = protector.Protect(after.DateOfBirth.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
                    traveller.Nationality = after.Nationality;
                    traveller.RegisteredNationality = traveller.RegisteredNationality is null ? null : after.Nationality;
                    break;
                case DataRequestKind.Restriction:
                    traveller.Status = ProfileStatus.Suspended;
                    break;
                case DataRequestKind.Deletion:
                    traveller.Status = ProfileStatus.Suspended;
                    request.ErasureDueAt = now.AddDays(retention.DeletionHoldDays);
                    var account = await session.GetAsync<UserAccount>(traveller.AccountId, cancellationToken);
                    account.Active = false;
                    break;
            }

            traveller.UpdatedAt = now;
        }

        await vaultAudit.AppendAsync(session, new AuditEntry(actor, "data-subject.decided", AuditOutcomes.Succeeded, TargetType: nameof(DataSubjectRequest), TargetId: request.Id.ToString(), Reason: $"{request.Kind} {request.Status}: {note.Trim()}", Purpose: Purpose), cancellationToken);
    }

    /// <summary>Erases the vault's personal data of profiles whose approved deletion passed its hold period. Evidence outcomes and the audit chain stay.</summary>
    public async Task<int> EraseDueAsync(CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var now = timeProvider.GetUtcNow();
        var due = await session.Query<DataSubjectRequest>().Where(r => r.ErasureDueAt != null && r.ErasureDueAt <= now && r.ErasedAt == null).Take(50).ToListAsync(cancellationToken);
        foreach (var request in due)
        {
            var traveller = await session.GetAsync<Traveller>(request.TravellerId, cancellationToken);
            traveller.GivenNamesProtected = null;
            traveller.SurnameProtected = null;
            traveller.DateOfBirthProtected = null;
            traveller.Nationality = null;
            traveller.RegisteredNationality = null;
            traveller.ResidencePermitProtected = null;
            traveller.UpdatedAt = now;
            foreach (var document in await session.Query<TravelDocument>().Where(d => d.TravellerId == traveller.Id).ToListAsync(cancellationToken))
            {
                document.NumberProtected = protector.Protect("ERASED");
                document.NumberLookup = $"erased:{document.Id:N}";
                document.Status = DocumentStatus.Cancelled;
                document.ChipDg1Protected = null;
                document.ChipSod = null;
            }

            foreach (var name in await session.Query<TravellerName>().Where(n => n.TravellerId == traveller.Id).ToListAsync(cancellationToken))
            {
                await session.DeleteAsync(name, cancellationToken);
            }

            foreach (var financial in await session.Query<FinancialDocument>().Where(f => f.TravellerId == traveller.Id).ToListAsync(cancellationToken))
            {
                await documents.RemoveAsync(financial, cancellationToken);
                financial.ExtractionProtected = null;
                financial.AssertionsProtected = null;
                financial.Status = FinancialDocumentStatus.Deleted;
            }

            // ADR-058: the traveller's uploaded documents go too; copies already sent stay with each destination's case.
            foreach (var attachment in await session.Query<TravellerAttachment>().Where(a => a.TravellerId == traveller.Id).ToListAsync(cancellationToken))
            {
                await documents.RemoveAsync(attachment, cancellationToken);
            }

            await session.Query<PassportChipRead>().Where(r => r.TravellerId == traveller.Id).DeleteAsync(cancellationToken);

            foreach (var check in await session.Query<DocumentReview>().Where(r => r.TravellerId == traveller.Id && r.Note != null).ToListAsync(cancellationToken))
            {
                check.Note = null;
            }

            foreach (var other in await session.Query<DataSubjectRequest>().Where(r => r.TravellerId == traveller.Id).ToListAsync(cancellationToken))
            {
                other.BeforeProtected = null;
                other.AfterProtected = null;
            }

            request.ErasedAt = now;
            await vaultAudit.AppendAsync(session, new AuditEntry("retention", "data-subject.erased", AuditOutcomes.Succeeded, TargetType: nameof(Traveller), TargetId: traveller.Id.ToString(), Purpose: Purpose), cancellationToken);
        }

        return due.Count;
    }

    private PersonalDetails? Read(string? protectedJson) =>
        protectedJson is null ? null : JsonSerializer.Deserialize<PersonalDetails>(protector.Unprotect(protectedJson), Json);

    private static PersonalDetails Normalise(PersonalDetails p) =>
        new(p.GivenNames.Trim().ToUpperInvariant(), p.Surname.Trim().ToUpperInvariant(), p.DateOfBirth, p.Nationality.Trim().ToUpperInvariant());
}
