using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;

namespace Vnti.Wallet.App.Services;

/// <summary>What the traveller does at the home service, the same calls the portal makes.</summary>
public sealed partial class HomeApi
{
    /// <summary>ADR-079: who is signed in and whether an application was sent; the menu follows it.</summary>
    public Task<TravellerSessionView> SessionAsync(CancellationToken ct) => GetAsync<TravellerSessionView>("/api/traveller/session", ct);

    /// <summary>The language of the messages the service sends.</summary>
    public Task SaveLanguageAsync(string language, CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Put, "/api/traveller/language", new { language }, ct, quiet: true);

    // The profile

    public Task<ProfileView> ProfileAsync(CancellationToken ct, bool quiet = false) => GetAsync<ProfileView>("/api/traveller/profile", ct, quiet);

    public Task SavePersonalAsync(PersonalInput details, CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Put, "/api/traveller/profile/personal", details, ct);

    public Task SaveNamesAsync(IReadOnlyList<NameInput> names, CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Put, "/api/traveller/profile/names", names, ct);

    public Task SaveContactAsync(ContactDetails? contact, CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Put, "/api/traveller/profile/contact", new { contact }, ct);

    public async Task<EmployerDetails?> EmployerAsync(CancellationToken ct) => (await GetAsync<EmployerAnswer>("/api/traveller/profile/employer", ct)).Employer;

    /// <summary>Saves or removes the employer; returns the destinations that already held it and were told.</summary>
    public async Task<IReadOnlyList<string>> SaveEmployerAsync(EmployerDetails? employer, CancellationToken ct) =>
        (await SendAsync<EmployerSaved>(HttpMethod.Put, "/api/traveller/profile/employer", new { employer }, ct))?.Informed ?? [];

    public Task<List<DocumentTypeView>> DocumentTypesAsync(CancellationToken ct) => GetAsync<List<DocumentTypeView>>("/api/traveller/document-types", ct);

    public Task<DocumentView> SaveDocumentAsync(DocumentInput document, CancellationToken ct) => SendAsync<DocumentView>(HttpMethod.Post, "/api/traveller/profile/documents", document, ct);

    public Task RemoveDocumentAsync(Guid id, CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Delete, $"/api/traveller/profile/documents/{id}", null, ct);

    /// <summary>ADR-079: the picture of the photo page of a passport without a chip, for an officer of the home country only.</summary>
    internal Task SavePassportPageAsync(Guid documentId, PickedFile page, CancellationToken ct) =>
        SendAsync<JsonNode>(HttpMethod.Post, $"/api/traveller/profile/documents/{documentId}/page", new { page.MediaType, contentBase64 = Convert.ToBase64String(page.Content) }, ct);

    public Task<byte[]> PassportPageAsync(Guid documentId, CancellationToken ct) => BytesAsync($"/api/traveller/profile/documents/{documentId}/page", ct);

    /// <summary>ADR-083: the face found on that picture, which the selfie is compared with.</summary>
    public Task<byte[]> PagePortraitAsync(Guid documentId, CancellationToken ct) => BytesAsync($"/api/traveller/profile/documents/{documentId}/portrait", ct, quiet: true);

    /// <summary>ADR-083: takes over the passport this phone read; its chip is not asked for again.</summary>
    public Task<ProfileView> ReadPassportAsync(ChipDataInput chip, CancellationToken ct) => SendAsync<ProfileView>(HttpMethod.Post, "/api/traveller/profile/passport/chip", chip, ct);

    /// <param name="kind">"passport" or "live".</param>
    public Task<byte[]> PhotoAsync(string kind, CancellationToken ct, bool quiet = false) => BytesAsync($"/api/traveller/profile/photos/{kind}", ct, quiet);

    /// <summary>ADR-063: the home service's Active/Chip Authentication challenge, asked while the passport is still on the phone.</summary>
    public Task<ChipChallengeView> ChipChallengeAsync(byte[]? dg14, byte[]? dg15, CancellationToken ct) =>
        SendAsync<ChipChallengeView>(HttpMethod.Post, "/api/traveller/profile/chip/challenge", new { dg14 = dg14 is null ? null : Convert.ToBase64String(dg14), dg15 = dg15 is null ? null : Convert.ToBase64String(dg15) }, ct, quiet: true);

    /// <summary>ADR-075: opens one live face capture with the home country's identity provider.</summary>
    public Task<IdentityCaptureView> StartIdentityCaptureAsync(CancellationToken ct) =>
        SendAsync<IdentityCaptureView>(HttpMethod.Post, "/api/traveller/profile/identity-capture", null, ct);

    /// <param name="mrz">The two printed lines as this phone read them, which the service checks again.</param>
    public Task<ProfileView> VerifyIdentityAsync(string faceToken, string? mrz, CancellationToken ct) =>
        SendAsync<ProfileView>(HttpMethod.Post, "/api/traveller/profile/verify-identity", new { faceToken, mrz }, ct);

    // Documents and financial evidence

    /// <summary>ADR-040: the traveller's documents not yet sent, those of the profile among them.</summary>
    public Task<List<AttachmentView>> AttachmentsAsync(CancellationToken ct) => GetAsync<List<AttachmentView>>("/api/traveller/attachments", ct);

    /// <summary>ADR-040: the copies sent with the applications.</summary>
    public Task<List<AttachmentView>> SentAttachmentsAsync(CancellationToken ct) => GetAsync<List<AttachmentView>>("/api/traveller/attachments?sent=true", ct);

    /// <summary>ADR-063: keeps a document in the profile, by its type; the home checks format by content and size.</summary>
    internal Task<AttachmentView> UploadToProfileAsync(string requirementCode, PickedFile file, CancellationToken ct) =>
        SendAsync<AttachmentView>(HttpMethod.Post, "/api/traveller/attachments", new { destination = "*", productCode = "*", requirementCode, fileName = file.Name, file.MediaType, contentBase64 = Convert.ToBase64String(file.Content) }, ct);

    public Task<byte[]> AttachmentContentAsync(Guid id, CancellationToken ct) => BytesAsync($"/api/traveller/attachments/{id}/content", ct);

    public Task DeleteAttachmentAsync(Guid id, CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Delete, $"/api/traveller/attachments/{id}", null, ct);

    public Task<List<FinancialDocumentView>> FinancialAsync(CancellationToken ct) => GetAsync<List<FinancialDocumentView>>("/api/traveller/financial", ct);

    internal Task UploadFinancialAsync(PickedFile file, CancellationToken ct) =>
        SendAsync<JsonNode>(HttpMethod.Post, "/api/traveller/financial/documents", new { fileName = file.Name, file.MediaType, contentBase64 = Convert.ToBase64String(file.Content) }, ct);

    public Task<byte[]> FinancialContentAsync(Guid id, CancellationToken ct) => BytesAsync($"/api/traveller/financial/{id}/content", ct);

    public Task DeleteFinancialAsync(Guid id, CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Delete, $"/api/traveller/financial/{id}", null, ct);

    // Public information

    public async Task<List<CatalogueItem>> CatalogueAsync(CancellationToken ct) => await PublicAsync<List<CatalogueItem>>("/catalogue", ct) ?? [];

    /// <summary>ADR-051: the member countries as this home publishes them.</summary>
    public async Task<List<CountryProfileView>> CountryProfilesAsync(CancellationToken ct, bool quiet = false)
    {
        var profiles = await PublicAsync<List<CountryProfileView>>("/country-profiles", ct, quiet) ?? [];
        Pages.CountryLook.Learn(profiles);
        return profiles;
    }

    /// <summary>ADR-073: notices, questions and home texts the operator published; null before any.</summary>
    public Task<SharedContentView?> SharedContentAsync(CancellationToken ct, bool quiet = false) => PublicAsync<SharedContentView>("/shared-content", ct, quiet);

    /// <summary>ADR-098: the cities each member country lists for the address form, by its passport code.</summary>
    public async Task<IReadOnlyDictionary<string, List<City>>> CitiesAsync(CancellationToken ct) => await PublicAsync<Dictionary<string, List<City>>>("/cities", ct) ?? [];

    /// <summary>ADR-037: the destinations' keys for sealed answers.</summary>
    public async Task<AnswerKeys> AnswerKeysAsync(CancellationToken ct) => await PublicAsync<AnswerKeys>("/answer-keys", ct) ?? new AnswerKeys(false, []);

    // The application

    /// <summary>ADR-049: whether the home country approves first, or the country that holds the profile.</summary>
    public Task<FirstApprovalPreview> FirstApprovalAsync(CancellationToken ct) => GetAsync<FirstApprovalPreview>("/api/traveller/submissions/first-approval", ct);

    /// <param name="termsVersion">ADR-098: the version of the terms the traveller agreed to, here and below.</param>
    public Task SubmitAsync(IReadOnlyList<SubmissionItem> items, IReadOnlyDictionary<string, string>? homeAnswers, int termsVersion, CancellationToken ct) =>
        SendAsync<JsonNode>(HttpMethod.Post, "/api/traveller/submissions", new { items, consentGiven = true, homeAnswers, termsVersion }, ct);

    /// <summary>ADR-051: the traveller's applications, each with its country lines.</summary>
    public Task<List<SubmissionView>> SubmissionsAsync(CancellationToken ct, bool quiet = false) => GetAsync<List<SubmissionView>>("/api/traveller/submissions", ct, quiet);

    /// <summary>ADR-051 decision 3: add countries to the open application; only the new countries decide.</summary>
    public Task AddCountriesAsync(Guid submissionId, IReadOnlyList<SubmissionItem> items, int termsVersion, CancellationToken ct) =>
        SendAsync<JsonNode>(HttpMethod.Post, $"/api/traveller/submissions/{submissionId}/countries", new { items, consentGiven = true, termsVersion }, ct);

    /// <summary>ADR-051 decision 4: renew the given country lines of the application at once.</summary>
    public Task RenewApplicationAsync(Guid submissionId, IReadOnlyList<Guid> applications, int termsVersion, CancellationToken ct) =>
        SendAsync<JsonNode>(HttpMethod.Post, $"/api/traveller/submissions/{submissionId}/renew", new { consentGiven = true, applications, termsVersion }, ct);

    /// <summary>ADR-083: drops an application that was not paid yet.</summary>
    public Task DiscardAsync(Guid submissionId, CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Post, $"/api/traveller/submissions/{submissionId}/discard", null, ct);

    public Task<List<DraftView>> ApplicationsAsync(CancellationToken ct, bool quiet = false) => GetAsync<List<DraftView>>("/api/traveller/applications", ct, quiet);

    /// <summary>O37: the answer to an information request, with the form's answers and the requested documents.</summary>
    public Task RespondAsync(Guid id, Guid requestId, string? response, IReadOnlyDictionary<string, string>? answers, IReadOnlyList<ReplyFile>? files, CancellationToken ct) =>
        SendAsync<JsonNode>(HttpMethod.Post, $"/api/traveller/applications/{id}/response", new { informationRequestId = requestId, response, answers, files }, ct);

    public Task WithdrawAsync(Guid id, CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Post, $"/api/traveller/applications/{id}/withdraw", null, ct);

    public Task ReconsiderAsync(Guid id, string grounds, CancellationToken ct) =>
        SendAsync<JsonNode>(HttpMethod.Post, $"/api/traveller/applications/{id}/reconsideration", new { grounds }, ct);

    /// <summary>Binds an authorisation of the previous passport to the new one.</summary>
    public Task RelinkAsync(Guid id, CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Post, $"/api/traveller/applications/{id}/relink", null, ct);

    /// <summary>E-mails the transaction code for a wallet offer opened on another device (cross-device issuance).</summary>
    public Task EmailWalletCodeAsync(Guid id, CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Post, $"/api/traveller/applications/{id}/wallet-code", null, ct);

    // Card and wallet

    /// <summary>ADR-028: the combined card; null before the profile is complete.</summary>
    public async Task<CombinedCard?> CardAsync(CancellationToken ct) => await OrNoneAsync(GetAsync<CombinedCard>("/api/traveller/card", ct));

    /// <summary>ADR-082: a printed card, to this address.</summary>
    public Task OrderCardAsync(ContactDetails delivery, CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Post, "/api/traveller/card/orders", new { delivery }, ct);

    /// <summary>ADR-082: the link that adds the card to the phone's wallet, after the traveller agreed to what it shares.</summary>
    public Task<PhoneWalletLink> PhoneWalletAsync(CancellationToken ct) => SendAsync<PhoneWalletLink>(HttpMethod.Post, "/api/traveller/card/phone-wallet", new { consentGiven = true, language = L.Language }, ct);

    /// <summary>ADR-028: lost or replaced phone; every destination cancels wallet copies and sends a fresh offer.</summary>
    public Task ResetWalletAsync(CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Post, "/api/traveller/wallet/reset", null, ct);

    // Trips

    /// <summary>ADR-041: the traveller's trips and the destinations' answers; none before the profile is complete.</summary>
    public async Task<List<TripView>> TripsAsync(CancellationToken ct, bool quiet = false) => await OrNoneAsync(GetAsync<List<TripView>>("/api/traveller/trips", ct, quiet)) ?? [];

    public async Task<List<TripClearanceOption>> TripOptionsAsync(CancellationToken ct, bool quiet = false) => await OrNoneAsync(GetAsync<List<TripClearanceOption>>("/api/traveller/trips/options", ct, quiet)) ?? [];

    /// <summary>ADR-063: "Get clearance" for a trip, with a new selfie for the identity re-check.</summary>
    /// <param name="portraitDg2">The photo from the passport's chip; null for a passport without one, whose stored face the home service uses (ADR-079).</param>
    public Task<TripView> AddTripAsync(Guid draftId, string mode, string? serviceNumber, DateOnly arrivalDate, string? bookingReference,
        DateOnly departureDate, string purpose, int stayDays, string faceToken, string? portraitDg2, string? entryType, bool passportConfirmed, CancellationToken ct) =>
        SendAsync<TripView>(HttpMethod.Post, "/api/traveller/trips", new
        {
            draftId, mode, serviceNumber, arrivalDate = arrivalDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), bookingReference,
            departureDate = departureDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), purpose, stayDays, faceToken, portraitDg2, entryType, passportConfirmed,
        }, ct);

    public Task RemoveTripAsync(Guid id, CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Delete, $"/api/traveller/trips/{id}", null, ct);

    // Your data

    /// <summary>Everything the home service keeps about the traveller, as JSON.</summary>
    public Task<byte[]> ExportAsync(CancellationToken ct) => BytesAsync("/api/traveller/data-export", ct);

    public Task<List<DisclosureView>> DisclosuresAsync(CancellationToken ct) => GetAsync<List<DisclosureView>>("/api/traveller/disclosures", ct);

    public Task<List<DataRequestView>> DataRequestsAsync(CancellationToken ct) => GetAsync<List<DataRequestView>>("/api/traveller/data-requests", ct);

    public Task RequestDataAsync(string kind, string reason, PersonalInput? proposed, CancellationToken ct) =>
        SendAsync<JsonNode>(HttpMethod.Post, "/api/traveller/data-requests", new { kind, reason, proposed }, ct);

    /// <summary>409 means the profile is not complete yet: there is nothing to show, not a failure.</summary>
    private static async Task<T?> OrNoneAsync<T>(Task<T> call)
        where T : class
    {
        try
        {
            return await call;
        }
        catch (HomeException e) when (e.Status == HttpStatusCode.Conflict)
        {
            return null;
        }
    }

    private sealed record EmployerAnswer(EmployerDetails? Employer);

    private sealed record EmployerSaved(IReadOnlyList<string>? Informed);
}
