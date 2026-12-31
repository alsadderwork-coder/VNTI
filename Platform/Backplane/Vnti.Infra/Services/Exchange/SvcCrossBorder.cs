using System.Text.Json;
using System.Text.RegularExpressions;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Exchange;

/// <summary>OP items 13, 17, 19: a request made on the Country requests page: the application by number, the member asked, and why.</summary>
public sealed record CountryRequestInput(string ApplicationNumber, string ProviderCountry, string Purpose, string LegalBasisCode, IReadOnlyList<string> Scope, string? ExtraRequested = null);

public sealed record CrossBorderDecisionInput(bool Release, IReadOnlyList<string>? Scope, string Note, string? ExtraShared = null);

/// <summary>What the New request form offers: the other members, this country's legal bases, the scopes, its own response target.</summary>
public sealed record CountryRequestOptions(IReadOnlyList<string> Members, IReadOnlyList<Settings.CodedLabel> LegalBases, IReadOnlyList<string> Scopes, int ResponseDays);

/// <summary>A page of country requests, one direction, in the country's local-day range.</summary>
public sealed record CountryRequestQuery(CrossBorderDirection Direction, string? From, string? To, CrossBorderStatus? Status, string? ApplicationNumber, int Page = 1, int Size = 25);

/// <summary>Released data as it appears in the source country's signed answer.</summary>
public sealed record ReleasedApplication(string ApplicationNumber, string ProductCode, string Status, DateTimeOffset ReceivedAt, DateTimeOffset? DecidedAt);

public sealed record ReleasedDecision(string ApplicationNumber, string Outcome, string ReasonCode, string Stage, DateTimeOffset DecidedAt);

public sealed record ReleasedAuthorisation(string AuthorisationNumber, string ProductCode, string Status, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);

public sealed record ReleasedData(
    IReadOnlyList<ReleasedApplication>? Applications,
    IReadOnlyList<ReleasedDecision>? Decisions,
    IReadOnlyList<ReleasedAuthorisation>? Authorisations,
    MovementComplianceSummary? Movement = null);

/// <summary>The body the source node signs. Binds the answer to the request, both countries and the purpose.</summary>
public sealed record AttestationBody(
    Guid RequestId,
    string SourceCountry,
    string RequesterCountry,
    string Purpose,
    string LegalBasis,
    string Outcome,
    IReadOnlyList<string> ReleasedScope,
    ReleasedData? Data,
    string? Note,
    DateTimeOffset DecidedAt,
    string? ExtraShared = null);

public sealed record CrossBorderView(
    Guid Id,
    Guid RequestId,
    CrossBorderDirection Direction,
    string CounterpartCountry,
    string ApplicationNumber,
    string Purpose,
    string LegalBasis,
    IReadOnlyList<string> Scope,
    string RequestedBy,
    DateTimeOffset RequestedAt,
    CrossBorderStatus Status,
    IReadOnlyList<string> ReleasedScope,
    string? DecidedBy,
    string? DecisionNote,
    DateTimeOffset? DecidedAt,
    ReleasedData? Data,
    IReadOnlyDictionary<string, int>? AvailableRecords,
    DateTimeOffset? DueAt = null,
    bool Overdue = false,
    string? ExtraRequested = null,
    string? ExtraShared = null,
    IReadOnlyList<ClarificationEntry>? Clarifications = null);

/// <summary>O38: one turn of a clarification: <paramref name="From"/> is provider (the question) or requester (the answer).</summary>
public sealed record ClarificationEntry(string From, string Text, string? By, DateTimeOffset At);

/// <summary>O38: a question to the requester, a clarification to the provider, or the reason for withdrawing.</summary>
public sealed record CountryRequestTextInput(string Text);

/// <summary>
/// Country requests (FR-FED-003..007; OP items 17 to 19, ADR-066). The requesting node signs a request naming the person by
/// passport number, issuing country and date of birth (and earlier passports it holds) and sends it DIRECTLY to the
/// provider node; the traveller's hosting country never sees it. The provider matches the person against its own cases
/// by a keyed lookup; no match is answered "no record" at once. Otherwise its supervisor decides under its own law and
/// returns only the scopes it allows, in an answer signed by the provider node. Both sides keep the request and audit it,
/// and both flag it when the provider's response target has passed.
/// </summary>
public sealed partial class SvcCrossBorder(
    UnitOfWork unitOfWork,
    SvcAudit audit,
    NodeSettings settings,
    ISourceAttestations attestations,
    SvcCaseStatus caseStatus,
    IMemberDirectory members,
    Settings.CountrySettingsCache countrySettings,
    TimeProvider timeProvider,
    CaseAccess access)
{
    public const int MaxExtraText = 2000;
    public const int MaxPageSize = 100;

    public const string AuditPurpose = MessagePurposes.CrossBorderDataRequest;
    private const int MaxText = 500;

    public async Task<CrossBorderView> RequestAsync(CountryRequestInput input, string actor, CancellationToken cancellationToken)
    {
        var provider = (input.ProviderCountry ?? string.Empty).Trim().ToUpperInvariant();
        if (!CountryPattern().IsMatch(provider) || provider == settings.CountryValue || !members.Nodes().Contains(Deployments.Node(provider)))
        {
            throw ServiceProblemException.Invalid("providerCountry", "choose another member country");
        }

        var purpose = RequireText(input.Purpose, "purpose");
        var handling = (await countrySettings.GetAsync(cancellationToken)).Body.CaseHandling ?? new Settings.CaseHandlingSettings();
        var basis = handling.LegalBasisList.FirstOrDefault(b => b.Code == input.LegalBasisCode)
            ?? throw ServiceProblemException.Invalid("legalBasisCode", "choose a legal basis from this country's list");
        var legalBasis = Truncate($"{basis.Code}: {basis.Label.For("en")}", MaxText);
        var scope = ValidateScope(input.Scope, DataAccessScopes.All);
        var extra = OptionalText(input.ExtraRequested, "extraRequested");

        var session = unitOfWork.Session;
        var number = (input.ApplicationNumber ?? string.Empty).Trim();
        var application = await session.Query<DestinationApplication>().SingleOrDefaultAsync(a => a.ApplicationNumber == number, cancellationToken)
            ?? throw ServiceProblemException.Invalid("applicationNumber", "no application of this country has this number");
        // ADR-095: a case of a kind the person may not see answers as if it did not exist.
        if (!access.MaySee(application.Nationality))
        {
            throw ServiceProblemException.Invalid("applicationNumber", "no application of this country has this number");
        }

        if (application.ContentRedactedAt is not null)
        {
            throw ServiceProblemException.Conflict("redacted", "this application's content was removed under the retention rules");
        }

        var open = await session.Query<CrossBorderRequest>().AnyAsync(
            r => r.ApplicationId == application.Id && r.CounterpartCountry == provider && r.Status == CrossBorderStatus.Pending,
            cancellationToken);
        if (open)
        {
            throw ServiceProblemException.Conflict("pending", "a request to this country for this application is still pending");
        }

        // The person's current passport first, then earlier ones this country holds for the same subject.
        var package = caseStatus.ReadPackage(application);
        var documents = new List<CountryRequestDocument> { new(package.Document.Number, package.Document.IssuingCountry) };
        var earlier = await session.Query<DestinationApplication>()
            .Where(a => a.SubjectId == application.SubjectId && a.Id != application.Id && a.ContentRedactedAt == null).ToListAsync(cancellationToken);
        foreach (var other in earlier)
        {
            var document = caseStatus.ReadPackage(other).Document;
            if (!documents.Any(d => d.Number == document.Number && d.IssuingCountry == document.IssuingCountry))
            {
                documents.Add(new(document.Number, document.IssuingCountry));
            }
        }

        var now = timeProvider.GetUtcNow();
        var requestId = Guid.CreateVersion7();
        var body = new CountryRequestBody(requestId, settings.CountryValue, provider, application.ApplicationNumber, documents, package.Applicant.DateOfBirth,
            purpose, legalBasis, scope, extra, actor, now);
        var signed = attestations.Sign(Deployments.Node(provider), requestId, JsonSerializer.SerializeToElement(body, Outbox.JsonOptions));
        var row = CrossBorderRequest.Create(
            Guid.CreateVersion7(), settings.CountryValue, requestId, CrossBorderDirection.Outgoing, provider, application.Id,
            application.ApplicationNumber, application.SubjectId, purpose, legalBasis, scope, actor, now, now);
        row.RelayDeployment = Deployments.Node(provider);
        row.ExtraRequested = extra;
        await session.SaveAsync(row, cancellationToken);
        await session.EnqueueAsync(row.RelayDeployment, MessageTypes.CountryRequest, MessagePurposes.CrossBorderDataRequest, requestId.ToString(),
            new CountryRequestV1(requestId, signed), now, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(
            actor, "cross-border.requested", AuditOutcomes.Succeeded, settings.CountryValue,
            TargetType: "application", TargetId: application.Id.ToString(),
            Reason: $"{Describe(provider, legalBasis, scope)}; {documents.Count} document(s)", Purpose: purpose, CorrelationId: requestId.ToString()), cancellationToken);
        return await ViewAsync(row, now, cancellationToken);
    }

    public async Task<IReadOnlyList<CrossBorderView>> ForApplicationAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var rows = await unitOfWork.Session.Query<CrossBorderRequest>()
            .Where(r => r.ApplicationId == applicationId && r.Direction == CrossBorderDirection.Outgoing)
            .OrderByDescending(r => r.RequestedAt)
            .ToListAsync(cancellationToken);
        var views = new List<CrossBorderView>(rows.Count);
        foreach (var row in rows)
        {
            views.Add(ToView(row, await ReadReleasedAsync(row), null, timeProvider.GetUtcNow()));
        }

        return views;
    }

    /// <summary>
    /// Requesting node to this node, directly: checks the requester's signature, matches the person against this country's
    /// own cases and records the request for this country's supervisor. No match is answered "no record" at once.
    /// </summary>
    public async Task ReceiveRequestAsync(string sender, CountryRequestV1 message, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        if (await session.Query<CrossBorderRequest>().AnyAsync(r => r.RequestId == message.RequestId && r.Direction == CrossBorderDirection.Incoming, cancellationToken))
        {
            return;
        }

        var requester = Deployments.CountryOf(sender);
        var check = await attestations.VerifyAsync(message.Attestation, sender, message.RequestId);
        var request = check.IsValid ? check.Body?.Deserialize<CountryRequestBody>(Outbox.JsonOptions) : null;
        if (request is null || request.RequestId != message.RequestId || request.RequesterCountry != requester || request.ProviderCountry != settings.CountryValue
            || request.Documents is not { Count: > 0 and <= 10 })
        {
            await audit.AppendAsync(session, new AuditEntry(sender, "cross-border.request-rejected", AuditOutcomes.Denied, settings.CountryValue,
                Reason: "the request's signature or content did not verify", CorrelationId: message.RequestId.ToString()), cancellationToken);
            return;
        }

        var lookups = request.Documents.Select(d => SvcOwnHistory.PersonLookupOf(caseStatus.Protector, d.Number, d.IssuingCountry, request.DateOfBirth)).Distinct().ToList();
        var subjects = await session.Query<DestinationApplication>().Where(a => a.PersonLookup != null && lookups.Contains(a.PersonLookup))
            .Select(a => a.SubjectId).Distinct().ToListAsync(cancellationToken);

        var now = timeProvider.GetUtcNow();
        var handling = (await countrySettings.GetAsync(cancellationToken)).Body.CaseHandling ?? new Settings.CaseHandlingSettings();
        var scope = request.Scope.Where(DataAccessScopes.All.Contains).Distinct().ToList();
        var row = CrossBorderRequest.Create(
            Guid.CreateVersion7(), settings.CountryValue, request.RequestId, CrossBorderDirection.Incoming, request.RequesterCountry, null,
            Truncate(request.ApplicationNumber, 100), subjects.FirstOrDefault() ?? string.Empty, Truncate(request.Purpose, MaxText), Truncate(request.LegalBasis, MaxText),
            scope, Truncate(request.RequestedBy, 200), request.RequestedAt, now);
        row.RelayDeployment = sender;
        row.MatchedSubjects = string.Join(',', subjects);
        row.ExtraRequested = request.ExtraRequested is null ? null : Truncate(request.ExtraRequested, MaxExtraText);
        row.DueAt = now.AddDays(handling.RequestResponseDays);
        await session.SaveAsync(row, cancellationToken);
        await session.EnqueueAsync(sender, MessageTypes.CountryRequestAcknowledged, MessagePurposes.CrossBorderDataRequest, request.RequestId.ToString(),
            new CountryRequestAcknowledgedV1(request.RequestId, row.DueAt.Value), now, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(
            sender, "cross-border.received", AuditOutcomes.Succeeded, settings.CountryValue,
            TargetType: "subject", TargetId: row.SubjectId,
            Reason: $"{Describe(request.RequesterCountry, request.LegalBasis, scope)}; {subjects.Count} matching subject(s)", Purpose: row.Purpose,
            CorrelationId: request.RequestId.ToString()), cancellationToken);

        if (subjects.Count == 0)
        {
            await RespondAsync(row, DataAccessOutcomes.NoRecord, [], "No record of this person is held.", null, "system", cancellationToken);
        }
        else if (scope.Count == 0)
        {
            // Nothing the protocol allows was asked for: refuse at once rather than queue it.
            await RespondAsync(row, DataAccessOutcomes.Refused, [], "No requested scope is one this country can release.", null, "system", cancellationToken);
        }
    }

    /// <summary>The provider's acknowledgement: when its response target falls due.</summary>
    public async Task ReceiveAcknowledgementAsync(string sender, CountryRequestAcknowledgedV1 ack, CancellationToken cancellationToken)
    {
        var row = await unitOfWork.Session.Query<CrossBorderRequest>()
            .SingleOrDefaultAsync(r => r.RequestId == ack.RequestId && r.Direction == CrossBorderDirection.Outgoing, cancellationToken);
        if (row is not null && sender == Deployments.Node(row.CounterpartCountry))
        {
            row.DueAt = ack.DueAt;
        }
    }

    public async Task<CountryRequestOptions> OptionsAsync(CancellationToken cancellationToken)
    {
        var handling = (await countrySettings.GetAsync(cancellationToken)).Body.CaseHandling ?? new Settings.CaseHandlingSettings();
        var others = members.Nodes().Select(Deployments.CountryOf).OfType<string>().Where(c => c != settings.CountryValue).Order(StringComparer.Ordinal).ToList();
        return new CountryRequestOptions(others, handling.LegalBasisList, DataAccessScopes.All, handling.RequestResponseDays);
    }

    /// <summary>OP item 17: one tab of the Country requests page, newest first, in the country's local-day range.</summary>
    public async Task<(IReadOnlyList<CrossBorderView> Items, int Total)> ListAsync(CountryRequestQuery q, string actor, CancellationToken cancellationToken)
    {
        var handling = (await countrySettings.GetAsync(cancellationToken)).Body.CaseHandling ?? new Settings.CaseHandlingSettings();
        var now = timeProvider.GetUtcNow();
        var range = Core.Services.Common.DateRange.Parse(q.From, q.To, handling.Zone, now);
        var session = unitOfWork.Session;
        var query = session.Query<CrossBorderRequest>().Where(r => r.Direction == q.Direction);
        if (range is not null)
        {
            query = query.Where(r => r.RequestedAt >= range.From && r.RequestedAt < range.To);
        }

        if (q.Status is { } status)
        {
            // O38: the open view also lists requests waiting for a clarification.
            query = status == CrossBorderStatus.Pending
                ? query.Where(r => r.Status == CrossBorderStatus.Pending || r.Status == CrossBorderStatus.ClarificationRequested)
                : query.Where(r => r.Status == status);
        }

        if (q.ApplicationNumber is { Length: > 0 } number)
        {
            query = query.Where(r => r.ApplicationNumber == number.Trim());
        }

        var size = Math.Clamp(q.Size, 1, MaxPageSize);
        var page = Math.Max(1, q.Page);
        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(r => r.RequestedAt).Skip((page - 1) * size).Take(size).ToListAsync(cancellationToken);
        var views = new List<CrossBorderView>(rows.Count);
        foreach (var row in rows)
        {
            views.Add(await ViewAsync(row, now, cancellationToken));
        }

        await audit.AppendAsync(session, new AuditEntry(actor, q.Direction == CrossBorderDirection.Incoming ? "cross-border.incoming-listed" : "cross-border.outgoing-listed",
            AuditOutcomes.Succeeded, settings.CountryValue, Reason: $"{rows.Count} of {total}", Purpose: AuditPurpose), cancellationToken);
        return (views, total);
    }

    private async Task<CrossBorderView> ViewAsync(CrossBorderRequest row, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var available = row.Direction == CrossBorderDirection.Incoming && row.Status == CrossBorderStatus.Pending ? await CountAvailableAsync(Subjects(row), cancellationToken) : null;
        var data = row.Direction == CrossBorderDirection.Outgoing ? await ReadReleasedAsync(row) : null;
        return ToView(row, data, available, now);
    }

    public async Task<CrossBorderView> DecideAsync(Guid id, CrossBorderDecisionInput input, string actor, CancellationToken cancellationToken)
    {
        var note = RequireText(input.Note, "note");
        var session = unitOfWork.Session;
        var row = await session.GetAsync<CrossBorderRequest>(id, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (row is null || row.Direction != CrossBorderDirection.Incoming)
        {
            throw ServiceProblemException.NotFound("request");
        }

        if (row.Status != CrossBorderStatus.Pending)
        {
            throw ServiceProblemException.Conflict("decided", "this request is already decided");
        }

        var scope = input.Release ? ValidateScope(input.Scope, Split(row.Scope)) : [];
        await RespondAsync(row, input.Release ? DataAccessOutcomes.Released : DataAccessOutcomes.Refused, scope, note, OptionalText(input.ExtraShared, "extraShared"), actor, cancellationToken);
        return ToView(row, null, null, timeProvider.GetUtcNow());
    }

    /// <summary>Provider node to this node, directly: the provider's signed answer.</summary>
    public async Task ReceiveResponseAsync(DataAccessResponseV1 response, string sender, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var row = await session.Query<CrossBorderRequest>()
            .SingleOrDefaultAsync(r => r.RequestId == response.RequestId && r.Direction == CrossBorderDirection.Outgoing, cancellationToken);
        if (row is null || row.Status != CrossBorderStatus.Pending || row.RelayDeployment != sender)
        {
            return;
        }

        row.DecidedAt = response.RespondedAt;
        if (response.Outcome == DataAccessOutcomes.Undeliverable)
        {
            row.Status = CrossBorderStatus.Undeliverable;
            row.DecisionNote = Truncate(response.Note ?? "The request could not be delivered.", MaxText);
        }
        else
        {
            var body = await VerifyAsync(row, response.Attestation);
            if (body is null || body.Outcome != response.Outcome)
            {
                row.Status = CrossBorderStatus.InvalidResponse;
                row.DecisionNote = "The answer's signature or content did not verify; nothing from it is used.";
            }
            else
            {
                row.Status = body.Outcome switch
                {
                    DataAccessOutcomes.Released => CrossBorderStatus.Released,
                    DataAccessOutcomes.NoRecord => CrossBorderStatus.NoRecord,
                    _ => CrossBorderStatus.Refused,
                };
                row.ReleasedScope = string.Join(',', body.ReleasedScope);
                row.DecisionNote = body.Note is null ? null : Truncate(body.Note, MaxText);
                row.ExtraShared = body.ExtraShared is null ? null : Truncate(body.ExtraShared, MaxExtraText);
                row.Attestation = response.Attestation;
            }
        }

        await audit.AppendAsync(session, new AuditEntry(
            $"node:{row.CounterpartCountry}", "cross-border.answered",
            row.Status == CrossBorderStatus.InvalidResponse ? AuditOutcomes.Failed : AuditOutcomes.Succeeded, settings.CountryValue,
            TargetType: "application", TargetId: row.ApplicationId?.ToString(),
            Reason: $"{row.Status}; released [{row.ReleasedScope}]", Purpose: row.Purpose, CorrelationId: row.RequestId.ToString()), cancellationToken);
    }

    private async Task RespondAsync(CrossBorderRequest row, string outcome, IReadOnlyList<string> scope, string note, string? extraShared, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        var released = outcome == DataAccessOutcomes.Released;
        var data = released ? await CollectAsync(Subjects(row), scope, cancellationToken) : null;
        var body = new AttestationBody(row.RequestId, settings.CountryValue, row.CounterpartCountry, row.Purpose, row.LegalBasis, outcome, scope, data, note, now, extraShared);
        var attestation = attestations.Sign(Deployments.Node(row.CounterpartCountry), row.RequestId, JsonSerializer.SerializeToElement(body, Outbox.JsonOptions));

        row.Status = outcome switch
        {
            DataAccessOutcomes.Released => CrossBorderStatus.Released,
            DataAccessOutcomes.NoRecord => CrossBorderStatus.NoRecord,
            _ => CrossBorderStatus.Refused,
        };
        row.ReleasedScope = string.Join(',', scope);
        row.DecidedBy = actor;
        row.DecisionNote = note;
        row.ExtraShared = extraShared;
        row.DecidedAt = now;
        row.Attestation = attestation;

        // ADR-066: straight back to the requesting node; older rows answer the way they came.
        await session.EnqueueAsync(
            row.RelayDeployment,
            MessageTypes.DataAccessResponse,
            MessagePurposes.CrossBorderDataRequest,
            row.RequestId.ToString(),
            new DataAccessResponseV1(row.RequestId, outcome, attestation, null, now),
            now,
            cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(
            actor, outcome switch { DataAccessOutcomes.Released => "cross-border.released", DataAccessOutcomes.NoRecord => "cross-border.no-record", _ => "cross-border.refused" },
            AuditOutcomes.Succeeded, settings.CountryValue,
            TargetType: "subject", TargetId: row.SubjectId,
            Reason: $"to {row.CounterpartCountry}; released [{row.ReleasedScope}]; {note}{(extraShared is null ? string.Empty : "; extra information shared")}", Purpose: row.Purpose, CorrelationId: row.RequestId.ToString()), cancellationToken);
    }

    private async Task<ReleasedData> CollectAsync(IReadOnlyList<string> subjects, IReadOnlyList<string> scope, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var applications = await session.Query<DestinationApplication>().Where(a => subjects.Contains(a.SubjectId)).OrderBy(a => a.ReceivedAt).ToListAsync(cancellationToken);

        List<ReleasedDecision>? decisions = null;
        if (scope.Contains(DataAccessScopes.DecisionHistory))
        {
            var ids = applications.Select(a => a.Id).ToList();
            var numbers = applications.ToDictionary(a => a.Id, a => a.ApplicationNumber);
            var rows = await session.Query<Decision>().Where(d => ids.Contains(d.ApplicationId)).OrderBy(d => d.DecidedAt).ToListAsync(cancellationToken);
            decisions = rows.Select(d => new ReleasedDecision(numbers[d.ApplicationId], d.Outcome.ToString(), d.ReasonCode, d.Stage.ToString(), d.DecidedAt)).ToList();
        }

        List<ReleasedAuthorisation>? authorisations = null;
        if (scope.Contains(DataAccessScopes.AuthorisationStatus))
        {
            var rows = await session.Query<Authorisation>().Where(a => subjects.Contains(a.SubjectId)).OrderBy(a => a.ValidFrom).ToListAsync(cancellationToken);
            authorisations = rows.Select(a => new ReleasedAuthorisation(a.AuthorisationNumber, a.ProductCode, a.Status.ToString(), a.ValidFrom, a.ValidUntil)).ToList();
        }

        var released = scope.Contains(DataAccessScopes.ApplicationHistory)
            ? applications.Select(a => new ReleasedApplication(a.ApplicationNumber, a.ProductCode, a.Status.ToString(), a.ReceivedAt, a.DecidedAt)).ToList()
            : null;
        // OP item 16: movement compliance is no longer released; the field stays empty for older peers.
        return new ReleasedData(released, decisions, authorisations, null);
    }

    private async Task<IReadOnlyDictionary<string, int>> CountAvailableAsync(IReadOnlyList<string> subjects, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var ids = subjects.Count == 0 ? [] : await session.Query<DestinationApplication>().Where(a => subjects.Contains(a.SubjectId)).Select(a => a.Id).ToListAsync(cancellationToken);
        var decisions = ids.Count == 0 ? 0 : await session.Query<Decision>().CountAsync(d => ids.Contains(d.ApplicationId), cancellationToken);
        var authorisations = subjects.Count == 0 ? 0 : await session.Query<Authorisation>().CountAsync(a => subjects.Contains(a.SubjectId), cancellationToken);
        return new Dictionary<string, int>
        {
            [DataAccessScopes.ApplicationHistory] = ids.Count,
            [DataAccessScopes.DecisionHistory] = decisions,
            [DataAccessScopes.AuthorisationStatus] = authorisations,
        };
    }

    private async Task<AttestationBody?> VerifyAsync(CrossBorderRequest row, string? attestation)
    {
        if (string.IsNullOrEmpty(attestation))
        {
            return null;
        }

        var check = await attestations.VerifyAsync(attestation, Deployments.Node(row.CounterpartCountry), row.RequestId);
        if (!check.IsValid || check.Body is not { } element)
        {
            return null;
        }

        var body = element.Deserialize<AttestationBody>(Outbox.JsonOptions);
        return body is not null
            && body.RequestId == row.RequestId
            && body.SourceCountry == row.CounterpartCountry
            && body.RequesterCountry == settings.CountryValue
            && body.ReleasedScope.All(Split(row.Scope).Contains)
            ? body
            : null;
    }

    /// <summary>Released data is shown only from an attestation that still verifies.</summary>
    private async Task<ReleasedData?> ReadReleasedAsync(CrossBorderRequest row) =>
        row.Status == CrossBorderStatus.Released ? (await VerifyAsync(row, row.Attestation))?.Data : null;

    private static CrossBorderView ToView(CrossBorderRequest r, ReleasedData? data, IReadOnlyDictionary<string, int>? available, DateTimeOffset now) => new(
        r.Id, r.RequestId, r.Direction, r.CounterpartCountry, r.ApplicationNumber, r.Purpose, r.LegalBasis, Split(r.Scope), r.RequestedBy,
        r.RequestedAt, r.Status, Split(r.ReleasedScope), r.DecidedBy, r.DecisionNote, r.DecidedAt, data, available,
        r.DueAt, r.Status == CrossBorderStatus.Pending && r.DueAt is { } due && due < now, r.ExtraRequested, r.ExtraShared, Clarifications(r));

    /// <summary>The provider's matched subjects; rows from before ADR-066 carry the one subject the home mapped.</summary>
    private static List<string> Subjects(CrossBorderRequest row) =>
        row.MatchedSubjects is null ? (row.SubjectId.Length == 0 ? [] : [row.SubjectId]) : [.. Split(row.MatchedSubjects)];

    private static string? OptionalText(string? value, string field)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        return text.Length <= MaxExtraText ? text : throw ServiceProblemException.Invalid(field, $"at most {MaxExtraText} characters");
    }

    private static List<string> ValidateScope(IReadOnlyList<string>? scope, IReadOnlyList<string> allowed)
    {
        var list = (scope ?? []).Select(s => s.Trim()).Distinct().ToList();
        if (list.Count == 0 || list.Any(s => !allowed.Contains(s)))
        {
            throw ServiceProblemException.Invalid("scope", $"choose one or more of: {string.Join(", ", allowed)}");
        }

        return list;
    }

    private static string RequireText(string? value, string field)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > MaxText)
        {
            throw ServiceProblemException.Invalid(field, $"{field} is required (at most {MaxText} characters)");
        }

        return text;
    }

    private static string Describe(string counterpart, string legalBasis, IEnumerable<string> scope) =>
        $"{counterpart}; basis: {legalBasis}; scope [{string.Join(',', scope)}]";

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max];

    private static string[] Split(string? value) => string.IsNullOrEmpty(value) ? [] : value.Split(',', StringSplitOptions.RemoveEmptyEntries);

    [GeneratedRegex("^[A-Z]{2}$")]
    private static partial Regex CountryPattern();

    /// <summary>O38: the provider asks the requester to clarify; the request waits and its response target is paused.</summary>
    public async Task<CrossBorderView> AskClarificationAsync(Guid id, CountryRequestTextInput input, string actor, CancellationToken cancellationToken)
    {
        var question = RequireClarificationText(input.Text, "text");
        var row = await LockAsync(id, CrossBorderDirection.Incoming, cancellationToken);
        if (row.Status != CrossBorderStatus.Pending)
        {
            throw ServiceProblemException.Conflict("not-open", "only an open request can be clarified");
        }

        var now = timeProvider.GetUtcNow();
        row.Status = CrossBorderStatus.ClarificationRequested;
        AddClarification(row, new ClarificationEntry("provider", question, actor, now));
        await unitOfWork.Session.EnqueueAsync(row.RelayDeployment, MessageTypes.CountryRequestClarification, MessagePurposes.CrossBorderDataRequest, row.RequestId.ToString(),
            new CountryRequestClarificationV1(row.RequestId, question, now), now, cancellationToken);
        await AuditAsync(row, actor, "cross-border.clarification-asked", $"asked {row.CounterpartCountry} to clarify", cancellationToken);
        return ToView(row, null, null, now);
    }

    /// <summary>O38: the requester's node receives the provider's question.</summary>
    public async Task ReceiveClarificationAsync(string sender, CountryRequestClarificationV1 message, CancellationToken cancellationToken)
    {
        var row = await unitOfWork.Session.Query<CrossBorderRequest>()
            .SingleOrDefaultAsync(r => r.RequestId == message.RequestId && r.Direction == CrossBorderDirection.Outgoing, cancellationToken);
        if (row is null || sender != Deployments.Node(row.CounterpartCountry) || row.Status != CrossBorderStatus.Pending)
        {
            return;
        }

        row.Status = CrossBorderStatus.ClarificationRequested;
        AddClarification(row, new ClarificationEntry("provider", Truncate(message.Question, MaxExtraText), null, message.AskedAt));
        await AuditAsync(row, sender, "cross-border.clarification-received", $"{row.CounterpartCountry} asks for a clarification", cancellationToken);
    }

    /// <summary>O38: the requester answers the provider's question; the request is open again at the provider.</summary>
    public async Task<CrossBorderView> ClarifyAsync(Guid id, CountryRequestTextInput input, string actor, CancellationToken cancellationToken)
    {
        var answer = RequireClarificationText(input.Text, "text");
        var row = await LockAsync(id, CrossBorderDirection.Outgoing, cancellationToken);
        if (row.Status != CrossBorderStatus.ClarificationRequested)
        {
            throw ServiceProblemException.Conflict("no-question", "the provider has not asked anything about this request");
        }

        var now = timeProvider.GetUtcNow();
        row.Status = CrossBorderStatus.Pending;
        AddClarification(row, new ClarificationEntry("requester", answer, actor, now));
        await unitOfWork.Session.EnqueueAsync(Deployments.Node(row.CounterpartCountry), MessageTypes.CountryRequestClarified, MessagePurposes.CrossBorderDataRequest, row.RequestId.ToString(),
            new CountryRequestClarifiedV1(row.RequestId, answer, now), now, cancellationToken);
        await AuditAsync(row, actor, "cross-border.clarified", $"clarification sent to {row.CounterpartCountry}", cancellationToken);
        return ToView(row, null, null, now);
    }

    /// <summary>O38: the provider receives the clarification; its response target starts again and the requester is told the new date.</summary>
    public async Task ReceiveClarifiedAsync(string sender, CountryRequestClarifiedV1 message, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var row = await session.Query<CrossBorderRequest>()
            .SingleOrDefaultAsync(r => r.RequestId == message.RequestId && r.Direction == CrossBorderDirection.Incoming, cancellationToken);
        if (row is null || sender != row.RelayDeployment || row.Status != CrossBorderStatus.ClarificationRequested)
        {
            return;
        }

        var handling = (await countrySettings.GetAsync(cancellationToken)).Body.CaseHandling ?? new Settings.CaseHandlingSettings();
        var now = timeProvider.GetUtcNow();
        row.Status = CrossBorderStatus.Pending;
        row.DueAt = now.AddDays(handling.RequestResponseDays);
        AddClarification(row, new ClarificationEntry("requester", Truncate(message.Answer, MaxExtraText), null, message.AnsweredAt));
        await session.EnqueueAsync(sender, MessageTypes.CountryRequestAcknowledged, MessagePurposes.CrossBorderDataRequest, row.RequestId.ToString(),
            new CountryRequestAcknowledgedV1(row.RequestId, row.DueAt.Value), now, cancellationToken);
        await AuditAsync(row, sender, "cross-border.clarification-received", $"{row.CounterpartCountry} clarified the request", cancellationToken);
    }

    /// <summary>O38: the requester withdraws a request that is not answered yet; the provider can no longer answer it.</summary>
    public async Task<CrossBorderView> WithdrawAsync(Guid id, CountryRequestTextInput input, string actor, CancellationToken cancellationToken)
    {
        var reason = RequireClarificationText(input.Text, "text");
        var row = await LockAsync(id, CrossBorderDirection.Outgoing, cancellationToken);
        if (row.Status is not (CrossBorderStatus.Pending or CrossBorderStatus.ClarificationRequested))
        {
            throw ServiceProblemException.Conflict("answered", "only a request that is not answered yet can be withdrawn");
        }

        var now = timeProvider.GetUtcNow();
        row.Status = CrossBorderStatus.Withdrawn;
        row.DecisionNote = reason;
        row.DecidedBy = actor;
        row.DecidedAt = now;
        await unitOfWork.Session.EnqueueAsync(Deployments.Node(row.CounterpartCountry), MessageTypes.CountryRequestWithdrawn, MessagePurposes.CrossBorderDataRequest, row.RequestId.ToString(),
            new CountryRequestWithdrawnV1(row.RequestId, reason, now), now, cancellationToken);
        await AuditAsync(row, actor, "cross-border.withdrawn", $"withdrawn from {row.CounterpartCountry}: {reason}", cancellationToken);
        return ToView(row, null, null, now);
    }

    /// <summary>O38: the provider receives the withdrawal; an answer already sent stays as it is.</summary>
    public async Task ReceiveWithdrawnAsync(string sender, CountryRequestWithdrawnV1 message, CancellationToken cancellationToken)
    {
        var row = await unitOfWork.Session.Query<CrossBorderRequest>()
            .SingleOrDefaultAsync(r => r.RequestId == message.RequestId && r.Direction == CrossBorderDirection.Incoming, cancellationToken);
        if (row is null || sender != row.RelayDeployment || row.Status is not (CrossBorderStatus.Pending or CrossBorderStatus.ClarificationRequested))
        {
            return;
        }

        row.Status = CrossBorderStatus.Withdrawn;
        row.DecisionNote = Truncate(message.Reason, MaxExtraText);
        row.DecidedAt = message.WithdrawnAt;
        await AuditAsync(row, sender, "cross-border.withdrawn", $"{row.CounterpartCountry} withdrew the request", cancellationToken);
    }

    private async Task<CrossBorderRequest> LockAsync(Guid id, CrossBorderDirection direction, CancellationToken cancellationToken)
    {
        var row = await unitOfWork.Session.GetAsync<CrossBorderRequest>(id, global::NHibernate.LockMode.Upgrade, cancellationToken);
        return row is null || row.Direction != direction ? throw ServiceProblemException.NotFound("request") : row;
    }

    private Task AuditAsync(CrossBorderRequest row, string actor, string action, string reason, CancellationToken cancellationToken) =>
        audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, action, AuditOutcomes.Succeeded, settings.CountryValue,
            TargetType: "subject", TargetId: row.SubjectId, Reason: reason, Purpose: row.Purpose, CorrelationId: row.RequestId.ToString()), cancellationToken);

    private static string RequireClarificationText(string? value, string field)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length is < 3 or > MaxExtraText
            ? throw ServiceProblemException.Invalid(field, $"write 3 to {MaxExtraText} characters")
            : text;
    }

    private static IReadOnlyList<ClarificationEntry>? Clarifications(CrossBorderRequest row) =>
        row.ClarificationsJson is null ? null : JsonSerializer.Deserialize<List<ClarificationEntry>>(row.ClarificationsJson, Outbox.JsonOptions);

    private static void AddClarification(CrossBorderRequest row, ClarificationEntry entry)
    {
        var list = Clarifications(row)?.ToList() ?? [];
        list.Add(entry);
        row.ClarificationsJson = JsonSerializer.Serialize(list, Outbox.JsonOptions);
    }
}
