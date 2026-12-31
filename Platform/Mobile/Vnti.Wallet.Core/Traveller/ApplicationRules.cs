using System.Buffers.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Vnti.Wallet.Core.Texts;

namespace Vnti.Wallet.Core.Traveller;

/// <summary>One type of document the chosen services ask for (ADR-063): asked once, for the profile, whichever countries need it.</summary>
public sealed record DocumentNeed(string Code, AttachmentRequirement Requirement, string? DefaultLanguage, bool Required, IReadOnlyList<string> MediaTypes, int MaxSizeKb);

/// <summary>A document type the hosting country does not send to a destination that asks for it (ADR-063).</summary>
public sealed record WithheldDocument(string Destination, AttachmentRequirement Requirement, string? DefaultLanguage);

/// <summary>
/// The decisions the guided application makes on the traveller's side, the same as the portal's (offer.ts, documents.ts,
/// profile-actions.ts; ADR-079). The home service decides again on everything that is sent.
/// </summary>
public static class ApplicationRules
{
    /// <summary>A country whose request ended can be asked again; an expired authorisation is renewed instead (ADR-051).</summary>
    private static readonly HashSet<string> Ended = ["Refused", "NotAccepted", "NotForwarded", "Withdrawn", "Revoked"];
    private static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private const int RenewalDays = 90;
    private static readonly string[] AllTypes = ["application/pdf", "image/jpeg", "image/png"];

    /// <summary>
    /// The countries a traveller can choose, one service each (ADR-053). A lanes-only country takes no applications but may
    /// offer a lane enrolment. A member's citizen never chooses their own country: it approves first by itself.
    /// </summary>
    public static IReadOnlyList<CatalogueItem> Offered(IEnumerable<CatalogueItem> catalogue, IEnumerable<CountryProfileView> countries, FirstApprovalPreview? first, IEnumerable<string>? included = null)
    {
        var closed = countries.Where(c => c.Participation == "lanesOnly").Select(c => c.Country).ToHashSet();
        var already = (included ?? []).ToHashSet();
        var own = first?.Kind == "home" ? first.Country : null;
        return
        [
            .. catalogue
                .Where(c => (!closed.Contains(c.Destination) || c.Publication.Kind == "laneEnrolment") && !already.Contains(c.Destination) && c.Destination != own)
                .GroupBy(c => c.Destination)
                .Select(g => g.FirstOrDefault(c => c.Publication.Kind != "laneEnrolment") ?? g.First()),
        ];
    }

    /// <summary>The countries already in the open application.</summary>
    public static IReadOnlyList<string> Included(SubmissionView? open) =>
        [.. (open?.Applications ?? []).Where(a => a.Role != "HomeApproval" && !Ended.Contains(a.Status)).Select(a => a.Destination).Distinct()];

    /// <summary>The home country's own approval, when it asks for documents: it is not among the services a traveller chooses.</summary>
    public static IReadOnlyList<CatalogueItem> HomeAsking(FirstApprovalPreview? first) =>
        first is { Kind: "home", Country: { } country, Publication: { Attachments.Count: > 0 } publication }
            ? [new CatalogueItem(country, first.ProductCode ?? string.Empty, 0, first.ProductName ?? string.Empty, publication)]
            : [];

    /// <summary>
    /// Every document type the given services ask for. It is required when a service of a chosen country requires it and the
    /// hosting country sends that type there. The accepted formats are those all of them take, the size the smallest.
    /// </summary>
    public static IReadOnlyList<DocumentNeed> Documents(IEnumerable<CatalogueItem> asking, IReadOnlySet<string> chosen, IReadOnlySet<string> withheld) =>
    [
        .. asking
            .SelectMany(i => (i.Publication.Attachments ?? []).Select(r => (Item: i, Requirement: r)))
            .GroupBy(a => a.Requirement.Code)
            .Select(g =>
            {
                var common = g.Select(a => Accepted(a.Requirement)).Aggregate((a, b) => [.. a.Intersect(b)]);
                return new DocumentNeed(
                    g.Key,
                    g.First().Requirement,
                    g.First().Item.Publication.DefaultLanguage,
                    g.Any(a => a.Requirement.Required && chosen.Contains(a.Item.Destination) && !withheld.Contains($"{a.Item.Destination}:{g.Key}")),
                    common.Count > 0 ? common : [.. g.SelectMany(a => Accepted(a.Requirement)).Distinct()],
                    g.Min(a => a.Requirement.MaxSizeKb));
            })
            .OrderByDescending(d => d.Required)
            .ThenBy(d => d.Code, StringComparer.Ordinal),
    ];

    /// <summary>What the chosen countries ask for and will not get, to say so before the application is sent.</summary>
    public static IReadOnlyList<WithheldDocument> Withheld(IEnumerable<CatalogueItem> chosen, IReadOnlySet<string> withheld) =>
        [.. chosen.SelectMany(i => (i.Publication.Attachments ?? []).Where(r => withheld.Contains($"{i.Destination}:{r.Code}")).Select(r => new WithheldDocument(i.Destination, r, i.Publication.DefaultLanguage)))];

    public static IReadOnlySet<string> WithheldBy(IEnumerable<CountryProfileView> countries, string home) =>
        (countries.FirstOrDefault(c => c.Country == home)?.WithheldDocuments ?? []).ToHashSet();

    /// <summary>The form for an applicant's nationality: the one that lists it, else the one for every other nationality (ADR-059).</summary>
    public static ApplicantFormView? FormFor(IReadOnlyList<ApplicantFormView>? forms, string? nationality) =>
        forms?.FirstOrDefault(f => nationality is not null && f.Nationalities?.Contains(nationality) == true)
        ?? forms?.FirstOrDefault(f => f.Nationalities is null or { Count: 0 });

    /// <summary>Whether every required question and form field of a service has an answer.</summary>
    public static bool Answered(Publication service, string? nationality, IReadOnlyDictionary<string, string>? answers)
    {
        var form = FormFor(service.Forms, nationality)?.Layout?.Controls().Where(c => c.Kind != "heading" && c.Required).Select(c => c.Id) ?? [];
        return service.Questions.Where(q => q.Required).Select(q => q.Id).Concat(form).All(id => answers?.GetValueOrDefault(id) is { Length: > 0 });
    }

    public static bool HasQuestions(Publication service, string? nationality) =>
        service.Questions.Count > 0 || FormFor(service.Forms, nationality)?.Layout is not null;

    /// <summary>The statuses in which corrected details and a removed passport are still accepted: the identity check has not passed yet.</summary>
    public static bool BeforeIdentityCheck(ProfileView profile) => profile.Status is "Incomplete" or "CorrectionRequired" or "IdentityPending";

    /// <summary>Someone of the home country is looking at the profile: the traveller waits.</summary>
    public static bool UnderReview(ProfileView profile) => profile.Status is "DuplicateReview" or "ContinuityReview" or "DocumentReview";

    public static DocumentView? Passport(ProfileView profile) => profile.Documents.LastOrDefault(d => d is { Status: "Active", DocumentType: "P" });

    /// <summary>
    /// The passport step is done (ADR-083): the chip was read, once, or a picture of the page is there for a passport whose
    /// chip is missing or cannot be read (ADR-079). For a new application the chip is read again (ADR-086).
    /// </summary>
    public static bool PassportReady(ProfileView profile) =>
        Passport(profile) is { } p && (p.WithoutChip ? p.HasPagePicture : p.ChipRead || !(BeforeIdentityCheck(profile) || profile.IdentityCheckDue));

    /// <summary>The identity check of this application is done (ADR-086): one made for an earlier application does not count.</summary>
    public static bool IdentityReady(ProfileView profile) => profile is { Status: "Active", IdentityCheckDue: false };

    /// <summary>
    /// An identity check can be made: there is a passport to compare the selfie with, and nobody is looking at the profile.
    /// Once verified, the check may be repeated (ADR-086).
    /// </summary>
    public static bool CanCheckIdentity(ProfileView profile) =>
        profile.Personal is not null && !UnderReview(profile) && Passport(profile) is { } p && (p.WithoutChip ? p.HasPagePicture : p.ChipRead || !BeforeIdentityCheck(profile));

    /// <summary>
    /// The check starts with reading the chip: after a check that passed, the service keeps nothing of the chip to compare a
    /// new selfie with (ADR-086).
    /// </summary>
    public static bool ChipFirst(ProfileView profile) =>
        Passport(profile) is { WithoutChip: false } p && !BeforeIdentityCheck(profile) && !(profile.IdentityCheckDue && p.ChipRead);

    /// <summary>What the answer to an identity check says: it passed, and nobody has to look at it.</summary>
    public static bool CheckPassed(ProfileView profile) => profile is { Status: "Active", CheckPassed: not false };

    public static string? Nationality(ProfileView profile) => profile.RegisteredNationality ?? profile.Personal?.Nationality;

    /// <summary>
    /// After an identity check that did not pass: which checks failed and why, one line each (ADR-077); empty when it passed
    /// or an officer looks at it.
    /// </summary>
    public static IReadOnlyList<string> IdentityProblem(ProfileView profile, TextCatalogue texts)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(texts);
        if (CheckPassed(profile) || UnderReview(profile))
        {
            return [];
        }

        List<EvidenceView> failed = [.. profile.Evidence
            .GroupBy(e => e.Kind)
            .Select(g => g.MaxBy(e => e.ObservedAt)!)
            .Where(e => e.Outcome is not ("Passed" or "NotChecked") && !e.Informative)];
        // The home service's own verdict on the document repeats the chip's: one problem, one line, and not about the country.
        var chip = failed.Exists(e => e.Kind is "ChipPassiveAuthentication" or "ChipAuthenticity");
        List<string> lines = [.. failed
            .Where(e => !(chip && e is { Kind: "DocumentAuthenticity", Provider: "vnti-home" }))
            .Select(e =>
            {
                if (e is { Kind: "DocumentDataMatch", Mismatches.Count: > 0 })
                {
                    // What differs, once: the name is one field for the traveller (ADR-083).
                    return texts.T("profile.identity.mismatch", ("fields", string.Join(texts.IsRightToLeft ? "، " : ", ", e.Mismatches.Select(m => m is "surname" or "givenNames" ? "name" : m).Distinct().Select(m => texts.T($"profile.identity.field.{m}")))));
                }

                string[] keys = [$"profile.identity.why.{e.Kind}.{e.ReasonCode}", $"profile.identity.why.{e.Kind}", "profile.identity.why.other"];
                return $"{texts.Status(e.Kind)}: {texts.T(keys.First(k => texts.Has(k)))}";
            })];
        // No failed check: an officer asked for another picture or refused the passport, which the passport part explains.
        return lines.Count == 0 ? [] : [texts.T("profile.identity.failed"), .. lines];
    }

    /// <summary>The country lines that can be renewed: from 90 days before the expiry, or after it, and never twice.</summary>
    public static IReadOnlyList<DraftView> Renewable(SubmissionView submission, DateTimeOffset now)
    {
        var renewed = Renewing(submission);
        return
        [
            .. submission.Applications.Where(a => a.Role != "HomeApproval" && !renewed.Contains(a.Id)
                && (a.Status == "Expired" || (a.Status == "Granted" && a.ValidUntil is { } until && until <= now.AddDays(RenewalDays)))),
        ];
    }

    /// <summary>ADR-098: the day renewal opens for the approval that ends first; null when one can be renewed already or none is valid.</summary>
    public static DateTimeOffset? RenewalOpens(SubmissionView submission, DateTimeOffset now)
    {
        if (!submission.Open || Renewable(submission, now).Count > 0)
        {
            return null;
        }

        var renewed = Renewing(submission);
        return submission.Applications.Where(a => a is { Role: not "HomeApproval", Status: "Granted" } && !renewed.Contains(a.Id)).Min(a => a.ValidUntil)?.AddDays(-RenewalDays);
    }

    /// <summary>
    /// ADR-096, ADR-098: whether a country can still be added to the open application (true) or every member is in it
    /// (false). Null for a closed application or a draft, and when there is no list of countries to say it from.
    /// </summary>
    public static bool? CanAddCountry(IReadOnlyList<CatalogueItem> catalogue, IEnumerable<CountryProfileView> countries, FirstApprovalPreview? first, SubmissionView? submission) =>
        submission is { Open: true, IsDraft: false } && catalogue.Count > 0 ? Offered(catalogue, countries, first, Included(submission)).Count > 0 : null;

    /// <summary>The approvals a renewal was already asked for.</summary>
    private static HashSet<Guid> Renewing(SubmissionView submission) =>
        [.. submission.Applications.Where(a => a.Status is not ("NotAccepted" or "Withdrawn" or "Refused")).Select(a => a.RenewsDraftId).OfType<Guid>()];

    /// <summary>The countries that decide on the application, the first approval of the home country only when it is alone.</summary>
    public static IReadOnlyList<string> CountriesOf(SubmissionView submission) =>
        [.. submission.Applications.Where(a => a.Role != "HomeApproval" && a.RenewsDraftId is null).Select(a => a.Destination).DefaultIfEmpty(submission.FirstApprover).Distinct()];

    /// <summary>What an application waits for from the traveller, for the list of applications (ADR-088).</summary>
    public static IReadOnlyList<(string Kind, DraftView Line)> Waiting(SubmissionView submission, DateTimeOffset now) =>
    [
        .. submission.Applications.OrderBy(a => a.Role == "HomeApproval" ? 0 : 1).Select(a => (Kind: a switch
        {
            { Status: "PaymentRequired", CheckoutUrl: not null } => "payment",
            { Status: "InformationRequested", InformationRequest: not null } => "information",
            { IdentityCheckUrl: not null } => "identity",
            { Status: "RequiresRelink" } => "relink",
            _ => string.Empty,
        }, Line: a)).Where(w => w.Kind.Length > 0),
        .. (submission.Open ? Renewable(submission, now) : []).Select(a => ("renew", a)),
    ];

    /// <summary>ADR-094: approvals a country suspended, revoked or made valid again, said on the list and on the application.</summary>
    public static IReadOnlyList<(string Kind, DraftView Line)> ApprovalChanges(SubmissionView submission) =>
    [
        .. submission.Applications.OrderBy(a => a.Role == "HomeApproval" ? 0 : 1).Select(a => (Kind: a switch
        {
            { Status: "Suspended" } => "suspended",
            { Status: "Revoked" } => "revoked",
            { Status: "Granted", ReinstatedAt: not null } => "reinstated",
            _ => string.Empty,
        }, Line: a)).Where(c => c.Kind.Length > 0),
    ];

    /// <summary>ADR-093: the arrival day passed and the country did not answer; that is never a refusal.</summary>
    public static bool Unanswered(TripView trip, DateOnly today) => trip.Status == "checking" && trip.ArrivalDate < today;

    /// <summary>
    /// ADR-098: the coming trips, the nearest first, and the past ones, the latest first. A trip is past once its day of
    /// arrival is over, or when it was cancelled; the day is the traveller's own.
    /// </summary>
    public static (IReadOnlyList<TripView> Upcoming, IReadOnlyList<TripView> Past) SortTrips(IEnumerable<TripView> trips, DateOnly today)
    {
        var past = trips.ToLookup(t => t.Status == "cancelled" || t.ArrivalDate < today);
        return ([.. past[false].OrderBy(t => t.ArrivalDate)], [.. past[true].OrderByDescending(t => t.ArrivalDate)]);
    }

    /// <summary>
    /// ADR-098: the plain text of the terms as the portal reads it: an empty line ends a paragraph, "## " starts a heading.
    /// </summary>
    public static IReadOnlyList<(bool Heading, string Text)> TermsBlocks(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<(bool Heading, string Text)> blocks = [];
        var open = false;
        foreach (var line in text.Split('\n').Select(l => l.Trim()))
        {
            var heading = line.StartsWith("## ", StringComparison.Ordinal);
            if (heading)
            {
                blocks.Add((true, line[3..].Trim()));
            }
            else if (line.Length > 0 && open)
            {
                blocks[^1] = (false, $"{blocks[^1].Text}\n{line}");
            }
            else if (line.Length > 0)
            {
                blocks.Add((false, line));
            }

            open = line.Length > 0 && !heading;
        }

        return blocks;
    }

    /// <summary>The traveller's indicative total for a service: what this country charges, and nothing when it takes no payment (ADR-059, ADR-074).</summary>
    public static decimal IndicativeTotal(Publication service, bool expedited = false, string? nationality = null)
    {
        if (service.PaymentRequired == false)
        {
            return 0;
        }

        var own = service.Fees.Where(f => f.AppliesWhen == "always" || (expedited && f.AppliesWhen == "expedited")).Where(f => nationality is null || f.ExemptNationalities?.Contains(nationality) != true).Sum(f => f.Amount);
        return own > 0 ? own + ((expedited ? service.PlatformFee?.ExpeditedAmount : null) ?? service.PlatformFee?.Amount ?? 0) : 0;
    }

    /// <summary>What is due when the application is sent: the first approver's fee, and that of each chosen country that charges one (ADR-098).</summary>
    public static IReadOnlyList<(string Country, decimal Amount, string Currency)> FeesOf(FirstApprovalPreview first, IEnumerable<CatalogueItem> chosen, string? nationality)
    {
        ArgumentNullException.ThrowIfNull(first);
        IEnumerable<(string Country, Publication Service)> charging = chosen.Select(i => (i.Destination, i.Publication));
        if (first is { Kind: "home", Publication: { } own })
        {
            charging = charging.Prepend((first.Country ?? string.Empty, own));
        }

        return [.. charging.Select(c => (c.Country, Amount: IndicativeTotal(c.Service, nationality: nationality), c.Service.Currency)).Where(f => f.Amount > 0)];
    }

    /// <summary>
    /// What the destination's signed authorisation says: its number, and every claim to read. Null when there is none. The
    /// signature is not checked here: the page only shows it, and verifiers check it with the destination.
    /// </summary>
    public static (string Number, string Claims)? Authorisation(string? credentialJws)
    {
        if (credentialJws?.Split('.') is not [_, var payload, ..])
        {
            return null;
        }

        try
        {
            using var claims = JsonDocument.Parse(Base64Url.DecodeFromChars(payload));
            var number = claims.RootElement.TryGetProperty("vnti_authz", out var authorisation) && authorisation.ValueKind == JsonValueKind.Object && authorisation.TryGetProperty("number", out var value)
                ? value.ToString() : string.Empty;
            return (number, JsonSerializer.Serialize(claims.RootElement, Readable));
        }
        catch (Exception e) when (e is FormatException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether this checkout is the one the traveller just paid: the provider sends the traveller back a moment before its
    /// signed confirmation reaches the country, and until then the Pay button stays away, so nobody pays twice.
    /// </summary>
    public static bool IsConfirming(string? paid, string? checkoutUrl) =>
        !string.IsNullOrEmpty(paid) && Uri.TryCreate(checkoutUrl, UriKind.Absolute, out var url) && url.AbsolutePath.Split('/')[^1] == paid;

    private static IReadOnlyList<string> Accepted(AttachmentRequirement r) => r.MediaTypes is { Count: > 0 } ? r.MediaTypes : AllTypes;
}
