using System.Globalization;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Identity;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Integration;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Security;
using Vnti.Infra.Security.Chip;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Travellers;

/// <param name="DeclaresLatestVisit">
/// For a national of a non-member country: the traveller declares that this member country is the one they visited
/// last (ADR-030). No proof is asked; the identity verification with this country is the check.
/// </param>
/// <param name="FirstVisit">
/// ADR-034: for a national of a non-member country who has never visited a member, a declaration that this member
/// country is the one they intend to visit first. Destinations verify them in their own workflows.
/// </param>
/// <param name="ResidencePermitNumber">
/// ADR-061: for a national of a non-member country, the number of a residence permit this member country issued. The
/// home service checks it against the country's register; a valid permit makes the traveller a resident.
/// </param>
public sealed record PersonalDetails(string GivenNames, string Surname, DateOnly DateOfBirth, string Nationality, bool? DeclaresLatestVisit = null, bool? FirstVisit = null, string? ResidencePermitNumber = null)
{
    /// <summary>ADR-083: the name as one field, as written in the passport: given names, then surname.</summary>
    public string FullName => PassportNames.Full(GivenNames, Surname);
}

/// <summary>ADR-061: the residence permit the register confirmed, as the traveller sees it.</summary>
public sealed record ResidenceView(string Country, string PermitNumberMasked, DateOnly ValidUntil);

/// <param name="IssuingCountry">ADR-083: not asked for a passport. Until its chip or printed lines were read it counts as issued by the country of the nationality.</param>
/// <param name="WithoutChip">ADR-079: no chip to read, so an officer checks a picture of the page.</param>
/// <param name="ChipUnreadable">ADR-083: the passport has a chip, but this phone could not read it; the same officer check applies.</param>
public sealed record DocumentInput(string DocumentType, string? IssuingCountry, string Number, DateOnly ExpiresOn, bool WithoutChip = false, bool ChipUnreadable = false);

/// <param name="Number">
/// The full number, only in the owner's own profile and only for the document in use, so the forms show what was entered
/// (Ahmad 23 December 2026). Reviewers and lists get the masked number.
/// </param>
/// <param name="ChipRead">ADR-083: the chip was read and need not be read again.</param>
/// <param name="NameShortened">ADR-083: the chip holds a shortened name (Doc 9303 allows 39 characters), so the traveller writes it in full.</param>
public sealed record DocumentView(Guid Id, string DocumentType, string IssuingCountry, string NumberMasked, DateOnly ExpiresOn, DocumentStatus Status, ChipStatus ChipStatus, DateTimeOffset AddedAt, string? Number = null, bool WithoutChip = false, bool HasPagePicture = false,
    bool ChipUnreadable = false, bool ChipRead = false, bool NameShortened = false);

/// <summary>ADR-079: the officer's check of a passport without a chip, as its holder sees it: where it stands and the note to the traveller.</summary>
public sealed record PassportCheckView(DocumentReviewStatus Status, DateTimeOffset SentAt, DateTimeOffset? DecidedAt, string? Note);

/// <param name="ReasonCode">Why the check did not pass (EvidenceReasons), for the message to the traveller.</param>
/// <param name="Informative">ADR-083: the result is shown to officers but does not stop the traveller on this stack, so it is no reason to give them.</param>
/// <param name="Mismatches">ADR-063 (walkthrough item 6): for a failed document data match, the typed details the document does not show (surname, givenNames, dateOfBirth, nationality).</param>
public sealed record EvidenceView(Guid Id, Guid? DocumentId, EvidenceKind Kind, EvidenceOutcome Outcome, decimal? Confidence, string Provider, DateTimeOffset ObservedAt, string? Modality = null, IReadOnlyList<string>? Mismatches = null, string? ReasonCode = null, bool Informative = false);

public sealed record NameInput(string Script, string Purpose, string GivenNames, string Surname, string? TransliterationScheme);

public sealed record NameView(Guid Id, string Script, string Purpose, string GivenNames, string Surname, string? TransliterationScheme, DateTimeOffset AddedAt);

/// <param name="VettingBasis">home, visited, firstVisit or resident (ADR-030, ADR-034, ADR-061).</param>
/// <param name="Contact">ADR-051 decision 6: postal address and phone.</param>
/// <param name="IdentityCheckDue">ADR-086: a new application or a renewal needs a new identity check first (passport and live face).</param>
/// <param name="CheckPassed">ADR-086: only in the answer to an identity check: whether it passed. The status does not say so once an earlier check did.</param>
/// <param name="Residence">ADR-061: the confirmed residence permit of a resident.</param>
/// <param name="RegisteredName">ADR-096: the name given at registration, while the profile has none: the form starts with it.</param>
public sealed record ProfileView(Guid TravellerId, ProfileStatus Status, PersonalDetails? Personal, IReadOnlyList<DocumentView> Documents, IReadOnlyList<EvidenceView> Evidence, IReadOnlyList<NameView> Names, string? VettingBasis = null, ContactDetailsV1? Contact = null, ResidenceView? Residence = null, string? RegisteredNationality = null, IReadOnlyList<FacePhotoView>? Photos = null, PassportCheckView? PassportCheck = null, bool IdentityCheckDue = false, bool? CheckPassed = null, string? RegisteredName = null);

/// <summary>
/// The traveller's reusable profile (SRS 7.1, FR-ID) at the traveller's home service (ADR-031): personal details
/// and documents encrypted in the vault, identity verification through this country's own KYC provider (ADR-030),
/// and an exact identity lookup against this service's other profiles. No biometric gallery; a candidate duplicate
/// is never merged automatically, it goes to a reviewer.
/// </summary>
public sealed partial class SvcProfile(
    UnitOfWork vault,
    SvcAudit vaultAudit,
    FieldProtector protector,
    ChipAuthenticityTerminal chipAuthenticity,
    IdentityCaptureTerminal captures,
    IdentityCaptureOptions captureOptions,
    IIdentityVerificationProvider kyc,
    KycProviderRegistry kycProviders,
    HomeSettings home,
    SvcCatalogue catalogue,
    SvcTrustStore trustStore,
    DocumentTypeCatalogue documentTypes,
    SvcIdentityContinuity continuity,
    SvcFacePhotos photos,
    IResidencePermitRegistry residencePermits,
    TimeProvider timeProvider)
{
    public const int MaxNameVariants = 10;

    public async Task<Traveller> GetTravellerAsync(Guid accountId, CancellationToken cancellationToken) =>
        await vault.Session.Query<Traveller>().SingleOrDefaultAsync(t => t.AccountId == accountId, cancellationToken)
        ?? throw ServiceProblemException.NotFound("profile");

    public async Task<ProfileView> GetAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var traveller = await GetTravellerAsync(accountId, cancellationToken);
        var session = vault.Session;
        var documents = await session.Query<TravelDocument>().Where(d => d.TravellerId == traveller.Id && d.Status != DocumentStatus.Cancelled).OrderByDescending(d => d.AddedAt).ToListAsync(cancellationToken);
        var pages = await photos.PagesAsync([traveller.Id], cancellationToken);
        var check = await session.Query<DocumentReview>().Where(r => r.TravellerId == traveller.Id && r.Status != DocumentReviewStatus.Superseded).OrderByDescending(r => r.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        var evidence = await session.Query<EvidenceRecord>().Where(e => e.TravellerId == traveller.Id).OrderByDescending(e => e.ObservedAt).Take(50).ToListAsync(cancellationToken);
        var chipReads = await session.Query<PassportChipRead>().Where(r => r.TravellerId == traveller.Id).Select(r => r.Id).ToListAsync(cancellationToken);
        // ADR-086: for the next application the chip is read again, so what was read before no longer counts.
        var due = await IdentityChecks.DueAsync(session, traveller, cancellationToken);
        return new ProfileView(
            traveller.Id,
            traveller.Status,
            ReadPersonal(traveller),
            documents.Select(d => d.Status == DocumentStatus.Active ? ToView(d) with
            {
                Number = DecryptNumber(d),
                HasPagePicture = pages.Contains(d.Id),
                ChipRead = !d.WithoutChip && (chipReads.Contains(d.Id) || (d.ChipSod is not null && !BeforeIdentityCheck(traveller) && !due)),
                NameShortened = !d.WithoutChip && ChipHolder(d)?.NamesFull == true,
            } : ToView(d)).ToList(),
            evidence.Select(e => new EvidenceView(e.Id, e.DocumentId, e.Kind, e.Outcome, e.Confidence, e.Provider, e.ObservedAt, e.Modality,
                MismatchesOf(e), e.ReasonCode, IsInformative(e))).ToList(),
            await ReadNamesAsync(traveller.Id, cancellationToken),
            traveller.VettingBasis,
            ReadContact(traveller),
            ReadResidence(traveller),
            traveller.RegisteredNationality,
            (await photos.ListAsync([traveller.Id], cancellationToken))[traveller.Id].ToList(),
            check is null ? null : new PassportCheckView(check.Status, check.CreatedAt, check.ResolvedAt, check.Note),
            due,
            RegisteredName: traveller.SurnameProtected is null && await session.GetAsync<UserAccount>(accountId, cancellationToken) is { } account && !account.DisplayName.Contains('@', StringComparison.Ordinal) ? account.DisplayName : null);
    }

    /// <summary>Which typed details differ from the passport, for a data match that found a difference.</summary>
    public static IReadOnlyList<string>? MismatchesOf(EvidenceRecord evidence) =>
        evidence.Kind == EvidenceKind.DocumentDataMatch && evidence.ProviderReference.Contains(":mismatch:", StringComparison.Ordinal) ? evidence.ProviderReference[(evidence.ProviderReference.LastIndexOf(':') + 1)..].Split(',') : null;

    /// <summary>ADR-061: the confirmed residence permit, with the number masked.</summary>
    public ResidenceView? ReadResidence(Traveller traveller) =>
        traveller.VettingBasis == VettingBases.Resident && traveller.ResidencePermitProtected is not null && traveller.ResidenceValidUntil is { } until
            ? new ResidenceView(home.Country, Mask(protector.Unprotect(traveller.ResidencePermitProtected)), until)
            : null;

    private static string Mask(string number) => number.Length <= 3 ? new string('*', number.Length) : new string('*', number.Length - 3) + number[^3..];

    /// <summary>ADR-061 decision 5: the in-person confirmations recorded for the traveller, oldest first.</summary>
    public async Task<IReadOnlyList<InPersonConfirmationV1>> ConfirmationsAsync(Guid travellerId, CancellationToken cancellationToken) =>
        (await vault.Session.Query<InPersonConfirmation>().Where(c => c.TravellerId == travellerId).OrderBy(c => c.ConfirmedAt).ToListAsync(cancellationToken))
            .Select(c => new InPersonConfirmationV1(c.Country, c.ConfirmedAt)).ToList();

    /// <summary>ADR-051 decision 6: the traveller's address and phone, encrypted in the vault.</summary>
    public ContactDetailsV1? ReadContact(Traveller traveller) =>
        traveller.ContactProtected is null ? null : System.Text.Json.JsonSerializer.Deserialize<ContactDetailsV1>(protector.Unprotect(traveller.ContactProtected), Outbox.JsonOptions);

    /// <summary>
    /// ADR-051 decision 6: sets or removes the address and phone. A destination receives them only with a later
    /// application whose service asks for them; applications already sent keep what they received.
    /// </summary>
    public async Task<ContactDetailsV1?> SetContactAsync(Guid accountId, ContactDetailsV1? contact, CancellationToken cancellationToken)
    {
        var traveller = await GetTravellerAsync(accountId, cancellationToken);
        if (contact is not null)
        {
            contact = await ValidContactAsync(contact, ReadContact(traveller), cancellationToken);
        }

        traveller.ContactProtected = contact is null ? null : protector.Protect(System.Text.Json.JsonSerializer.Serialize(contact, Outbox.JsonOptions));
        traveller.UpdatedAt = timeProvider.GetUtcNow();
        await vaultAudit.AppendAsync(vault.Session, new AuditEntry(accountId.ToString(), contact is null ? "profile.contact-removed" : "profile.contact-updated", AuditOutcomes.Succeeded, home.Country, TargetType: nameof(Traveller), TargetId: traveller.Id.ToString()), cancellationToken);
        return contact;
    }

    /// <summary>The address as it is kept (ADR-098): the city from the list of its country where there is one. <paramref name="saved"/> stays valid as it is until its city changes.</summary>
    public async Task<ContactDetailsV1> ValidContactAsync(ContactDetailsV1 contact, ContactDetailsV1? saved, CancellationToken cancellationToken)
    {
        var valid = ValidContact(contact);
        return WithCity(valid, (await catalogue.CitiesAsync(cancellationToken)).GetValueOrDefault(valid.Country), saved);
    }

    public static ContactDetailsV1 WithCity(ContactDetailsV1 contact, IReadOnlyList<CityV1>? cities, ContactDetailsV1? saved)
    {
        if (cities is not { Count: > 0 })
        {
            return contact with { CityCode = null, CityNotListed = false };
        }

        if (contact.CityCode is { Length: > 0 } code && cities.FirstOrDefault(c => c.Code == code) is { } chosen)
        {
            return contact with { City = chosen.Name.For(null), CityCode = chosen.Code, CityNotListed = false };
        }

        if (string.IsNullOrEmpty(contact.CityCode) && cities.FirstOrDefault(c => c.Name.Values.Contains(contact.City, StringComparer.OrdinalIgnoreCase)) is { } named)
        {
            return contact with { City = named.Name.For(null), CityCode = named.Code, CityNotListed = false };
        }

        if (saved is not null && saved.Country == contact.Country && saved.City == contact.City)
        {
            return contact with { CityCode = saved.CityCode, CityNotListed = saved.CityNotListed || contact.CityNotListed };
        }

        return contact.CityNotListed
            ? contact with { CityCode = null }
            : throw ServiceProblemException.Invalid("city", "choose the city from the list, or say that it is not in the list and type it");
    }

    public static ContactDetailsV1 ValidContact(ContactDetailsV1 contact)
    {
        static string? Clean(string? value, int max, string field, bool required)
        {
            var v = value?.Trim();
            if (string.IsNullOrEmpty(v))
            {
                return required ? throw ServiceProblemException.Invalid(field, $"{field} is required") : null;
            }

            return v.Length > max || v.Any(char.IsControl) ? throw ServiceProblemException.Invalid(field, $"{field}: up to {max} characters") : v;
        }

        var country = (contact.Country ?? string.Empty).Trim().ToUpperInvariant();
        if (country.Length != 3 || !country.All(char.IsAsciiLetterUpper))
        {
            throw ServiceProblemException.Invalid("country", "country is an ICAO alpha-3 code");
        }

        var phone = Clean(contact.Phone, 20, "phone", true)!;
        if (!System.Text.RegularExpressions.Regex.IsMatch(phone, @"^\+[1-9][0-9 ]{6,18}$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromMilliseconds(100)))
        {
            throw ServiceProblemException.Invalid("phone", "phone in international form, for example +1 876 555 0100");
        }

        return new ContactDetailsV1(Clean(contact.AddressLine1, 120, "addressLine1", true)!, Clean(contact.AddressLine2, 120, "addressLine2", false), Clean(contact.City, 80, "city", true)!,
            Clean(contact.Region, 80, "region", false), Clean(contact.PostalCode, 20, "postalCode", false), country, phone,
            contact.CityCode?.Trim(), contact.CityNotListed);
    }

    public async Task<IReadOnlyList<NameView>> ReadNamesAsync(Guid travellerId, CancellationToken cancellationToken) =>
        (await vault.Session.Query<TravellerName>().Where(n => n.TravellerId == travellerId).OrderBy(n => n.AddedAt).ToListAsync(cancellationToken))
        .Select(n => new NameView(n.Id, n.Script, n.Purpose, protector.Unprotect(n.GivenNamesProtected), protector.Unprotect(n.SurnameProtected), n.TransliterationScheme, n.AddedAt))
        .ToList();

    /// <summary>
    /// Replaces the traveller's name variants (FR-ID-005). They are self-declared and do not change the
    /// verified primary name; each must be written in the script it claims.
    /// </summary>
    public async Task<IReadOnlyList<NameView>> SetNamesAsync(Guid accountId, IReadOnlyList<NameInput> names, CancellationToken cancellationToken)
    {
        if (names.Count > MaxNameVariants)
        {
            throw ServiceProblemException.Invalid("names", $"at most {MaxNameVariants} name variants");
        }

        foreach (var name in names)
        {
            if (!NameScripts.IsKnown(name.Script))
            {
                throw ServiceProblemException.Invalid("script", $"script must be one of {string.Join(", ", NameScripts.All)}");
            }

            if (!NamePurposes.All.Contains(name.Purpose))
            {
                throw ServiceProblemException.Invalid("purpose", "purpose must be native, alias or previous");
            }

            if (name.GivenNames is not { Length: > 0 and <= 100 } || name.Surname is not { Length: > 0 and <= 100 }
                || !NameScripts.Fits(name.Script, name.GivenNames) || !NameScripts.Fits(name.Script, name.Surname))
            {
                throw ServiceProblemException.Invalid("name", $"given names and surname must be written in the {name.Script} script, up to 100 characters each");
            }

            if (name.TransliterationScheme is { Length: > 60 })
            {
                throw ServiceProblemException.Invalid("transliterationScheme", "at most 60 characters");
            }
        }

        var traveller = await GetTravellerAsync(accountId, cancellationToken);
        var session = vault.Session;
        var now = timeProvider.GetUtcNow();
        foreach (var existing in await session.Query<TravellerName>().Where(n => n.TravellerId == traveller.Id).ToListAsync(cancellationToken))
        {
            await session.DeleteAsync(existing, cancellationToken);
        }

        foreach (var name in names)
        {
            await session.SaveAsync(
                TravellerName.Create(Guid.CreateVersion7(), traveller.Id, name.Script, name.Purpose, protector.Protect(name.GivenNames.Trim()), protector.Protect(name.Surname.Trim()), string.IsNullOrWhiteSpace(name.TransliterationScheme) ? null : name.TransliterationScheme.Trim(), now),
                cancellationToken);
        }

        await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "profile.names-updated", AuditOutcomes.Succeeded, TargetType: nameof(Traveller), TargetId: traveller.Id.ToString(), Reason: $"{names.Count} variants"), cancellationToken);
        return await ReadNamesAsync(traveller.Id, cancellationToken);
    }

    public IReadOnlyList<DocumentTypeDefinition> DocumentTypes => documentTypes.All;

    /// <summary>The active travel document (the passport), which binds authorisations and identity verification.</summary>
    public async Task<TravelDocument?> ActiveTravelDocumentAsync(Guid travellerId, CancellationToken cancellationToken) =>
        await vault.Session.Query<TravelDocument>().SingleOrDefaultAsync(d => d.TravellerId == travellerId && d.Status == DocumentStatus.Active && d.DocumentType == Core.Services.Identity.DocumentTypes.Passport, cancellationToken);

    /// <summary>The active document of a travel-document type (ADR-033 R1), such as a national identity card.</summary>
    public async Task<TravelDocument?> ActiveDocumentOfTypeAsync(Guid travellerId, string documentType, CancellationToken cancellationToken) =>
        documentType == Core.Services.Identity.DocumentTypes.Passport
            ? await ActiveTravelDocumentAsync(travellerId, cancellationToken)
            : await vault.Session.Query<TravelDocument>().Where(d => d.TravellerId == travellerId && d.Status == DocumentStatus.Active && d.DocumentType == documentType).OrderByDescending(d => d.ExpiresOn).FirstOrDefaultAsync(cancellationToken);

    /// <summary>Active supporting documents of the given types, for a product that asks for them.</summary>
    public async Task<IReadOnlyList<TravelDocument>> ActiveSupportingDocumentsAsync(Guid travellerId, IReadOnlyCollection<string> types, CancellationToken cancellationToken) =>
        types.Count == 0 ? [] : await vault.Session.Query<TravelDocument>().Where(d => d.TravellerId == travellerId && d.Status == DocumentStatus.Active && types.Contains(d.DocumentType)).ToListAsync(cancellationToken);

    public PersonalDetails? ReadPersonal(Traveller traveller) =>
        traveller.SurnameProtected is null
            ? null
            : new PersonalDetails(
                protector.Unprotect(traveller.GivenNamesProtected!),
                protector.Unprotect(traveller.SurnameProtected),
                DateOnly.ParseExact(protector.Unprotect(traveller.DateOfBirthProtected!), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                traveller.Nationality!);

    /// <summary>
    /// Passive Authentication by VNTI (FR-ID-015, 016) against the approved CSCA trust store. Chip not
    /// present, not readable, not supported and unverifiable are distinct states, never a failure.
    /// </summary>
    private async Task<EvidenceRecord> PassiveAuthenticationAsync(TravelDocument document, ChipReadData? chip, Guid travellerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (chip is null)
        {
            if (document.ChipStatus == ChipStatus.Verified)
            {
                document.ChipStatus = ChipStatus.NotReadable;
            }

            document.ChipDetail = $"chip {document.ChipStatus}";
            document.ChipCheckedAt = now;
            return Record(EvidenceOutcome.NotChecked, $"chip:{document.ChipStatus}");
        }

        byte[] sod;
        Dictionary<int, byte[]> groups;
        try
        {
            sod = Convert.FromBase64String(chip.Sod);
            groups = chip.DataGroups.ToDictionary(g => g.Key, g => Convert.FromBase64String(g.Value));
        }
        catch (FormatException)
        {
            document.ChipStatus = ChipStatus.NotReadable;
            document.ChipDetail = "chip data could not be decoded";
            document.ChipCheckedAt = now;
            return Record(EvidenceOutcome.Inconclusive, "chip:undecodable");
        }

        var anchors = ChipTrustMaterial.From(await trustStore.ActiveForAsync(document.IssuingCountry, cancellationToken));
        var pa = PassiveAuthenticator.Verify(sod, groups, anchors, now, DecryptNumber(document));
        foreach (var anchor in anchors)
        {
            anchor.Certificate.Dispose();
        }

        document.ChipStatus = pa.Outcome switch
        {
            PassiveAuthenticationOutcome.Passed => ChipStatus.Verified,
            PassiveAuthenticationOutcome.Failed => ChipStatus.Failed,
            _ => ChipStatus.Unverifiable,
        };
        document.ChipSod = chip.Sod;
        document.ChipDg1Protected = groups.TryGetValue(1, out var dg1) ? protector.Protect(Convert.ToBase64String(dg1)) : null;
        document.ChipCscaThumbprint = pa.CscaThumbprint;
        document.ChipDetail = pa.Reason;
        document.ChipCheckedAt = now;
        return Record(
            pa.Outcome switch
            {
                PassiveAuthenticationOutcome.Passed => EvidenceOutcome.Passed,
                PassiveAuthenticationOutcome.Failed => EvidenceOutcome.Failed,
                _ => EvidenceOutcome.Inconclusive,
            },
            $"csca:{pa.CscaThumbprint ?? "none"};ds:{pa.DocumentSignerSerial ?? "none"}",
            pa.NumberDiffers ? EvidenceReasons.ChipNumberDiffers : pa.Outcome == PassiveAuthenticationOutcome.Inconclusive ? EvidenceReasons.ChipNotCheckable : null);

        EvidenceRecord Record(EvidenceOutcome outcome, string reference, string? reasonCode = null)
        {
            var record = EvidenceRecord.Create(Guid.CreateVersion7(), travellerId, document.Id, EvidenceKind.ChipPassiveAuthentication, outcome, null, VntiEvidence.HomeProvider, reference, now, now.AddDays(365));
            record.Method = "passive-authentication (ICAO Doc 9303 Part 11)";
            record.ReasonCode = reasonCode;
            record.ProcessingLocation = VntiEvidence.HomeProvider;
            return record;
        }
    }

    private static (Vnti.Mrtd.MrzData Data, string Text)? ParsePrintedMrz(string printedMrz, DateTimeOffset now)
    {
        var lines = printedMrz.ToUpperInvariant().Replace("\r", string.Empty, StringComparison.Ordinal)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var text = string.Concat(lines);
        if (printedMrz.Length > 200 || lines.Length is not (2 or 3) || !text.All(Vnti.Mrtd.Mrz.IsMrzCharacter))
        {
            throw ServiceProblemException.Invalid("mrz", "the machine readable zone is two lines of 44 or three lines of 30 characters");
        }

        var data = Vnti.Mrtd.Mrz.Parse(string.Join('\n', lines), DateOnly.FromDateTime(now.UtcDateTime));
        if (data is null || !data.CheckDigitsValid)
        {
            throw ServiceProblemException.Invalid("mrz", "the machine readable zone was not read correctly (check digits): scan it again");
        }

        return (data, text);
    }

    /// <summary>ADR-063 (walkthrough item 9): the printed MRZ against the passport record and the typed details. Low assurance.</summary>
    private EvidenceRecord PrintedMrzMatch((Vnti.Mrtd.MrzData Data, string Text) printed, TravelDocument document, PersonalDetails typed, Guid travellerId, DateTimeOffset now)
    {
        var mismatches = new List<string>();
        if (!string.Equals(printed.Data.DocumentNumber.Replace("<", string.Empty, StringComparison.Ordinal), DecryptNumber(document), StringComparison.OrdinalIgnoreCase))
        {
            mismatches.Add("documentNumber");
        }

        if (!string.Equals(MrzHolderCheck.Country(printed.Data.IssuingState.Replace("<", string.Empty, StringComparison.Ordinal)), document.IssuingCountry, StringComparison.Ordinal))
        {
            mismatches.Add("issuingCountry");
        }

        if (printed.Data.DateOfExpiry != document.ExpiresOn)
        {
            mismatches.Add("dateOfExpiry");
        }

        if (MrzHolderCheck.Read(printed.Text) is { } holder)
        {
            mismatches.AddRange(MrzHolderCheck.Mismatches(holder, typed.Surname, typed.GivenNames, typed.DateOfBirth, typed.Nationality));
        }

        var record = EvidenceRecord.Create(Guid.CreateVersion7(), travellerId, document.Id, EvidenceKind.DocumentDataMatch, mismatches.Count == 0 ? EvidenceOutcome.Passed : EvidenceOutcome.Failed, null, VntiEvidence.HomeProvider,
            mismatches.Count == 0 ? "mrz-printed:match" : $"mrz-printed:mismatch:{string.Join(',', mismatches)}", now, now.AddDays(365));
        record.Method = "printed MRZ read on the traveller's phone, no chip (check digits verified by VNTI; low assurance: a photo does not prove the document is genuine)";
        record.ProcessingLocation = VntiEvidence.HomeProvider;
        record.AssuranceLevel = 1;
        return record;
    }

    /// <summary>The chip's answers to the home service's challenge, judged while the challenge is valid. Null when the chip offers no such check.</summary>
    private ChipAuthenticityResult? JudgeAuthenticity(Guid accountId, ChipReadData chip)
    {
        var groups = chip.DataGroups.Where(g => g.Key is 14 or 15).ToDictionary(g => g.Key, g => Convert.FromBase64String(g.Value));
        if (groups.Count == 0)
        {
            return null;
        }

        return chipAuthenticity.Check(accountId, chip, groups);
    }

    private static EvidenceRecord AuthenticityRecord(ChipAuthenticityResult check, Guid travellerId, Guid documentId, DateTimeOffset now)
    {
        var outcome = Enum.Parse<EvidenceOutcome>(check.Outcome);
        var methods = string.Join(" + ", new[] { check.ActiveAuthentication ? "active-authentication" : null, check.ChipAuthentication ? "chip-authentication" : null }.Where(m => m is not null));
        var record = EvidenceRecord.Create(Guid.CreateVersion7(), travellerId, documentId, EvidenceKind.ChipAuthenticity, outcome, null, VntiEvidence.HomeProvider,
            $"chip-authenticity:{check.Outcome.ToLowerInvariant()}:{(methods.Length == 0 ? "none" : methods)}", now, now.AddDays(365));
        record.Method = $"{(methods.Length == 0 ? "not run" : methods)} by the home service (ICAO Doc 9303 Part 11, section 6): {check.Detail}";
        record.ProcessingLocation = VntiEvidence.HomeProvider;
        return record;
    }

    /// <summary>
    /// ADR-063 (walkthrough item 6): compares the typed name, date of birth and nationality with the MRZ in DG1. Null
    /// when there is no readable DG1 (nothing to compare); Failed names the parts that differ, never their values.
    /// </summary>
    private static EvidenceRecord? DataMatch(ChipReadData? chip, PersonalDetails typed, Guid travellerId, Guid documentId, DateTimeOffset now)
    {
        if (chip is null || !chip.DataGroups.TryGetValue(1, out var dg1Base64))
        {
            return null;
        }

        MrzHolder? holder;
        try
        {
            holder = MrzHolderCheck.Read(Dg1.Mrz(Convert.FromBase64String(dg1Base64)));
        }
        catch (FormatException)
        {
            return null;
        }

        if (holder is null)
        {
            return null;
        }

        var mismatches = MrzHolderCheck.Mismatches(holder, typed.Surname, typed.GivenNames, typed.DateOfBirth, typed.Nationality);
        var record = EvidenceRecord.Create(Guid.CreateVersion7(), travellerId, documentId, EvidenceKind.DocumentDataMatch, mismatches.Count == 0 ? EvidenceOutcome.Passed : EvidenceOutcome.Failed, null, VntiEvidence.HomeProvider,
            mismatches.Count == 0 ? "chip-dg1:match" : $"chip-dg1:mismatch:{string.Join(',', mismatches)}", now, now.AddDays(365));
        record.Method = "chip DG1 compared with the typed details (ICAO Doc 9303 Parts 3, 4, 10)";
        record.ProcessingLocation = VntiEvidence.HomeProvider;
        return record;
    }

    public string DecryptNumber(TravelDocument document) => protector.Unprotect(document.NumberProtected);

    public string? DecryptChipDg1(TravelDocument document) => protector.UnprotectOptional(document.ChipDg1Protected);

    public async Task UpdatePersonalAsync(Guid accountId, PersonalDetails details, CancellationToken cancellationToken)
    {
        var traveller = await GetTravellerAsync(accountId, cancellationToken);
        if (traveller.Status is not (ProfileStatus.Incomplete or ProfileStatus.CorrectionRequired or ProfileStatus.IdentityPending))
        {
            throw ServiceProblemException.Conflict("verified", "verified identity details change only through a new verification");
        }

        // ADR-083: a passport may show one name only, which is then the surname (Doc 9303 Part 3).
        if (details.GivenNames is null || string.IsNullOrWhiteSpace(details.Surname) || details.Nationality is not { Length: 3 })
        {
            throw ServiceProblemException.Invalid("details", "the name, date of birth and a 3-letter nationality code (ICAO Doc 9303) are required");
        }

        // ADR-063 (walkthrough item 15): never in the future, not before 1900. Each country's minimum age is checked at apply.
        if (CountryRules.DateOfBirthProblem(details.DateOfBirth, DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime)) is { } dobProblem)
        {
            throw ServiceProblemException.Invalid("dateOfBirth", dobProblem);
        }

        // ADR-063 (walkthrough item 2): the nationality chosen when the account was created stays; a new nationality
        // comes only with a new passport through identity continuity (FR-ID-011).
        if (traveller.RegisteredNationality is { } registered && !string.Equals(registered, details.Nationality, StringComparison.OrdinalIgnoreCase))
        {
            throw ServiceProblemException.Invalid("nationality", $"your nationality was set to {registered} when you created your account");
        }

        traveller.GivenNamesProtected = protector.Protect(details.GivenNames.Trim().ToUpperInvariant());
        traveller.SurnameProtected = protector.Protect(details.Surname.Trim().ToUpperInvariant());
        traveller.DateOfBirthProtected = protector.Protect(details.DateOfBirth.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        traveller.Nationality = details.Nationality.ToUpperInvariant();
        var permit = string.IsNullOrWhiteSpace(details.ResidencePermitNumber) ? null : details.ResidencePermitNumber.Trim().ToUpperInvariant();
        // After the first entry (ADR-034 decision 5) the basis stays visited, even if the traveller edits their details.
        var basis = await VettingBasisAsync(traveller, details.DeclaresLatestVisit, details.FirstVisit, permit is not null, cancellationToken);
        if (basis == VettingBases.Resident)
        {
            await CheckResidencePermitAsync(accountId, traveller, permit!, details, cancellationToken);
        }
        else
        {
            traveller.ResidencePermitProtected = null;
            traveller.ResidenceValidUntil = null;
        }

        traveller.VettingBasis = basis == VettingBases.FirstVisit && traveller.VettingBasis == VettingBases.Visited ? VettingBases.Visited : basis;
        traveller.Status = ProfileStatus.IdentityPending;
        traveller.UpdatedAt = timeProvider.GetUtcNow();
        await vaultAudit.AppendAsync(vault.Session, new AuditEntry(accountId.ToString(), "profile.details-updated", AuditOutcomes.Succeeded, TargetType: nameof(Traveller), TargetId: traveller.Id.ToString()), cancellationToken);
    }

    /// <summary>Adds the first document, or replaces the active one (FR-ID-010: replacement supersedes, never edits).</summary>
    public async Task<DocumentView> AddDocumentAsync(Guid accountId, DocumentInput input, CancellationToken cancellationToken)
    {
        var traveller = await GetTravellerAsync(accountId, cancellationToken);
        // ADR-083: a passport's issuing country is not asked. The passport itself gives it; until then it is the nationality's.
        var issuedBy = string.IsNullOrWhiteSpace(input.IssuingCountry) && input.DocumentType == Core.Services.Identity.DocumentTypes.Passport
            ? traveller.Nationality ?? traveller.RegisteredNationality
            : input.IssuingCountry;
        if (string.IsNullOrWhiteSpace(input.Number) || issuedBy is not { Length: 3 } || string.IsNullOrWhiteSpace(input.DocumentType))
        {
            throw ServiceProblemException.Invalid("document", "document type, 3-letter issuing state and number are required");
        }

        var type = documentTypes.Find(input.DocumentType)
            ?? throw ServiceProblemException.Invalid("documentType", $"document type must be one of {string.Join(", ", documentTypes.All.Select(t => t.Code))}");

        // ADR-079: only a passport is asked for its chip. While an officer looks at one, it is not exchanged for another.
        var chipUnreadable = input.ChipUnreadable && type.Code == Core.Services.Identity.DocumentTypes.Passport;
        var withoutChip = chipUnreadable || (input.WithoutChip && type.Code == Core.Services.Identity.DocumentTypes.Passport);
        if (type.Code == Core.Services.Identity.DocumentTypes.Passport && traveller.Status == ProfileStatus.DocumentReview)
        {
            throw ServiceProblemException.Conflict("on-hold", "an officer is checking your passport; you can change it when the check is finished");
        }

        var now = timeProvider.GetUtcNow();
        if (input.ExpiresOn <= DateOnly.FromDateTime(now.UtcDateTime))
        {
            throw ServiceProblemException.Invalid("expired", "the document has expired");
        }

        var session = vault.Session;
        // Letters and digits only, as in the machine readable zone: a space or hyphen typed in the number is not part of it,
        // and the issuing country's records would not find the passport with it.
        var number = new string([.. input.Number.ToUpperInvariant().Where(char.IsLetterOrDigit)]);
        if (number.Length == 0)
        {
            throw ServiceProblemException.Invalid("document", "document type, 3-letter issuing state and number are required");
        }

        var lookup = protector.Lookup(number);
        var issuing = issuedBy.ToUpperInvariant();
        var same = await session.Query<TravelDocument>().FirstOrDefaultAsync(d => d.TravellerId == traveller.Id && d.DocumentType == type.Code && d.NumberLookup == lookup && d.Status == DocumentStatus.Active, cancellationToken);
        if (same is not null && string.IsNullOrWhiteSpace(input.IssuingCountry))
        {
            // Nothing was typed, so what the passport said before stands.
            issuing = same.IssuingCountry;
        }

        same = same?.IssuingCountry == issuing ? same : null;
        if (same is not null)
        {
            // Before the identity check the typed expiry date and the chip answer can still be corrected; the same passport is not added twice.
            if ((same.ExpiresOn != input.ExpiresOn || same.WithoutChip != withoutChip || same.ChipUnreadable != chipUnreadable) && traveller.Status is ProfileStatus.Incomplete or ProfileStatus.CorrectionRequired or ProfileStatus.IdentityPending)
            {
                same.ExpiresOn = input.ExpiresOn;
                same.WithoutChip = withoutChip;
                same.ChipUnreadable = chipUnreadable;
                if (withoutChip)
                {
                    await RemoveChipReadsAsync(traveller.Id, same.Id, cancellationToken);
                }

                await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "profile.document-corrected", AuditOutcomes.Succeeded, TargetType: nameof(TravelDocument), TargetId: same.Id.ToString()), cancellationToken);
                return ToView(same);
            }

            throw ServiceProblemException.Conflict("document-linked", "this document is already on your profile");
        }

        if (await RegisteredToAnotherAsync(traveller, type.Code, issuing, lookup, cancellationToken))
        {
            await vaultAudit.AppendAsync(new AuditEntry(accountId.ToString(), "profile.document-already-registered", AuditOutcomes.Failed, TargetType: nameof(Traveller), TargetId: traveller.Id.ToString()), cancellationToken);
            throw AlreadyRegistered(type.Code);
        }

        var document = TravelDocument.Create(Guid.CreateVersion7(), traveller.Id, type.Code, issuing, protector.Protect(number), lookup, input.ExpiresOn, now);
        document.WithoutChip = withoutChip;
        document.ChipUnreadable = chipUnreadable;
        // A new document replaces the active one of the same type only (FR-ID-006).
        var previous = await session.Query<TravelDocument>().Where(d => d.TravellerId == traveller.Id && d.DocumentType == type.Code && d.Status == DocumentStatus.Active).ToListAsync(cancellationToken);
        foreach (var old in previous)
        {
            await photos.RemovePageAsync(traveller.Id, old.Id, cancellationToken);
            await RemoveChipReadsAsync(traveller.Id, old.Id, cancellationToken);
            // Ahmad 24 December 2026: correcting a mistyped passport is not a renewal. A document nothing relies on yet is
            // taken off the profile; only one that passed the identity check or carried an application stays as history.
            if (await ReliedOnAsync(traveller, old, cancellationToken))
            {
                old.Status = DocumentStatus.Superseded;
                old.SupersededBy = document.Id;
                continue;
            }

            old.Status = DocumentStatus.Cancelled;
            foreach (var earlier in await session.Query<TravelDocument>().Where(d => d.TravellerId == traveller.Id && d.SupersededBy == old.Id).ToListAsync(cancellationToken))
            {
                earlier.SupersededBy = document.Id;
            }
        }

        // The partial unique index checks active documents at statement time; flush the supersede first.
        await session.FlushAsync(cancellationToken);
        await session.SaveAsync(document, cancellationToken);
        try
        {
            await session.FlushAsync(cancellationToken);
        }
        catch (global::NHibernate.Exceptions.GenericADOException e) when (e.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            // Two accounts sent the same passport at the same moment: the second one gets the same answer as a later one.
            throw AlreadyRegistered(type.Code);
        }

        await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), previous.Count > 0 ? "profile.document-replaced" : "profile.document-added", AuditOutcomes.Succeeded, TargetType: nameof(TravelDocument), TargetId: document.Id.ToString()), cancellationToken);

        if (previous.Count > 0 && type.TravelDocument)
        {
            // Every destination holding an authorisation bound to the replaced document learns that re-link is
            // needed (ADR-033 R1: an identity card replaced leaves passport-bound authorisations alone).
            var replacedIds = previous.Select(p => p.Id).ToList();
            var granted = await session.Query<DestinationDraft>().Where(d => d.TravellerId == traveller.Id && d.Status == DraftStatus.Granted && replacedIds.Contains(d.DocumentId)).Select(d => d.Destination).Distinct().ToListAsync(cancellationToken);
            var mappings = await session.Query<SubjectMapping>().Where(m => m.TravellerId == traveller.Id && granted.Contains(m.Destination)).ToListAsync(cancellationToken);
            foreach (var mapping in mappings)
            {
                await session.EnqueueAsync(Deployments.Node(mapping.Destination), MessageTypes.DocumentChanged, MessagePurposes.AuthorisationMaintenance, document.Id.ToString(), new DocumentChangedV1(mapping.SubjectId, now), now, cancellationToken);
            }
        }

        return ToView(document);
    }

    /// <summary>
    /// Ahmad 24 December 2026: the traveller removes a document, until the identity check has passed for it. After that a
    /// passport is only replaced, and the new one is verified again (FR-ID-010, 011). The record stays in the vault as
    /// cancelled because evidence refers to it; it is on no list and blocks no one else's registration.
    /// </summary>
    public async Task RemoveDocumentAsync(Guid accountId, Guid documentId, CancellationToken cancellationToken)
    {
        var traveller = await GetTravellerAsync(accountId, cancellationToken);
        var session = vault.Session;
        // The identity check takes the same lock, so a document is not removed while it is being verified.
        await session.LockAsync(traveller, LockMode.Upgrade, cancellationToken);
        await session.RefreshAsync(traveller, cancellationToken);
        var document = await session.Query<TravelDocument>().SingleOrDefaultAsync(d => d.Id == documentId && d.TravellerId == traveller.Id && d.Status == DocumentStatus.Active, cancellationToken)
            ?? throw ServiceProblemException.NotFound("document");
        var passport = document.DocumentType == Core.Services.Identity.DocumentTypes.Passport;
        if ((passport && !BeforeIdentityCheck(traveller)) || await ReliedOnAsync(traveller, document, cancellationToken))
        {
            throw ServiceProblemException.Conflict("document-in-use", passport
                ? "this passport passed the identity check or is used by an application; add your new passport to replace it"
                : "this document is used by an application; add the new one to replace it");
        }

        document.Status = DocumentStatus.Cancelled;
        await photos.RemovePageAsync(traveller.Id, document.Id, cancellationToken);
        await RemoveChipReadsAsync(traveller.Id, document.Id, cancellationToken);
        traveller.UpdatedAt = timeProvider.GetUtcNow();
        await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "profile.document-removed", AuditOutcomes.Succeeded, TargetType: nameof(TravelDocument), TargetId: document.Id.ToString()), cancellationToken);
    }

    private static bool BeforeIdentityCheck(Traveller traveller) => traveller.Status is ProfileStatus.Incomplete or ProfileStatus.CorrectionRequired or ProfileStatus.IdentityPending;

    /// <summary>
    /// Whether something was decided on this document: it was checked on a profile that is past the identity check, or an
    /// application carries it. A failed check does not count: it is what the traveller is correcting.
    /// </summary>
    private async Task<bool> ReliedOnAsync(Traveller traveller, TravelDocument document, CancellationToken cancellationToken) =>
        (!BeforeIdentityCheck(traveller) && await DocumentVerifiedAsync(document.Id, cancellationToken))
        || await vault.Session.Query<DestinationDraft>().AnyAsync(d => d.TravellerId == traveller.Id && d.DocumentId == document.Id, cancellationToken);

    /// <summary>
    /// Ahmad 23 December 2026: one passport belongs to one profile of this home country. Another profile holds the number
    /// when its document in use has it and was issued by the same country, or belongs to someone of the same nationality
    /// (so a different issuing country typed by mistake does not let the same passport in twice); or when it once passed
    /// the identity check there and was replaced since. Other home countries are not asked.
    /// </summary>
    private async Task<bool> RegisteredToAnotherAsync(Traveller traveller, string type, string issuing, string lookup, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var nationality = traveller.Nationality ?? traveller.RegisteredNationality;
        var others = await session.Query<TravelDocument>()
            .Where(d => d.TravellerId != traveller.Id && d.DocumentType == type && d.NumberLookup == lookup && (d.Status == DocumentStatus.Active || d.Status == DocumentStatus.Superseded))
            .Select(d => new { d.Id, d.TravellerId, d.IssuingCountry, d.Status }).Take(50).ToListAsync(cancellationToken);
        foreach (var other in others)
        {
            if (other.IssuingCountry != issuing
                && (nationality is null || !await session.Query<Traveller>().AnyAsync(t => t.Id == other.TravellerId && (t.Nationality == nationality || t.RegisteredNationality == nationality), cancellationToken)))
            {
                continue;
            }

            if (other.Status == DocumentStatus.Active
                || await session.Query<EvidenceRecord>().AnyAsync(e => e.DocumentId == other.Id && e.Kind == EvidenceKind.FaceMatch && e.Outcome == EvidenceOutcome.Passed, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    private static ServiceProblemException AlreadyRegistered(string type) => ServiceProblemException.Conflict("document-registered", type == Core.Services.Identity.DocumentTypes.Passport
        ? "this passport is already registered; if it is yours, sign in to the account that has it, or reset its password"
        : "this document is already registered; if it is yours, sign in to the account that has it, or reset its password");

    /// <summary>
    /// Runs identity verification on the active document: document authenticity, chip PA, liveness
    /// and face match from the KYC provider, then (first time) 1:N deduplication in the home service gallery.
    /// </summary>
    private const int MaxSodBase64 = 64 * 1024;
    private const int MaxDg1Base64 = 1024;

    /// <summary>ADR-075: DG2 with one portrait. Doc 9303 photos are usually 15 to 60 KB; this leaves room for larger ones.</summary>
    private const int MaxDg2Base64 = 1024 * 1024;

    private static bool AllowedGroup(int number, string? value, bool realCapture) => number switch
    {
        1 or 14 or 15 => value is { Length: > 0 and <= ChipAuthenticityTerminal.MaxDataGroupBase64 },
        2 => realCapture && value is { Length: > 0 and <= MaxDg2Base64 },
        _ => false,
    };

    public async Task<ProfileView> VerifyIdentityAsync(Guid accountId, string faceToken, CancellationToken cancellationToken, IReadOnlyList<BiometricCapture>? additionalCaptures = null, ChipReadData? appChip = null, string? printedMrz = null)
    {
        // ADR-063 (walkthrough item 9): a passport without a chip (or a phone without NFC) can send the printed MRZ the
        // app read on the device; VNTI checks its check digits again and records it as low-assurance evidence.
        var printed = appChip is null && printedMrz is not null ? ParsePrintedMrz(printedMrz, timeProvider.GetUtcNow()) : null;
        if (string.IsNullOrWhiteSpace(faceToken) || faceToken.Length > 200)
        {
            throw ServiceProblemException.Invalid("face", "a face capture reference is required");
        }

        var capture = captures.Check(accountId, faceToken);

        // ADR-027: the traveller app reads the chip itself and sends EF.SOD and DG1. DG2 (the face image) stays on the
        // phone with a simulated capture; ADR-075 takes it with a real one, for the comparison only.
        CheckChipInput(appChip, withPortrait: capture is not null);

        additionalCaptures ??= [];
        if (additionalCaptures.Any(c => !BiometricModalities.Additional.Contains(c.Modality) || string.IsNullOrWhiteSpace(c.Token) || c.Token.Length > 200)
            || additionalCaptures.Select(c => c.Modality).Distinct(StringComparer.Ordinal).Count() != additionalCaptures.Count)
        {
            throw ServiceProblemException.Invalid("captures", "additional captures are one fingerprint and one iris reference at most");
        }

        var traveller = await GetTravellerAsync(accountId, cancellationToken);
        var session = vault.Session;
        await session.LockAsync(traveller, LockMode.Upgrade, cancellationToken);
        var personal = ReadPersonal(traveller) ?? throw ServiceProblemException.Invalid("details", "add your personal details first");
        var document = await ActiveTravelDocumentAsync(traveller.Id, cancellationToken)
            ?? throw ServiceProblemException.Invalid("document", "add your passport first");
        if (traveller.Status is ProfileStatus.DuplicateReview or ProfileStatus.Suspended or ProfileStatus.ContinuityReview or ProfileStatus.DocumentReview)
        {
            throw ServiceProblemException.Conflict("on-hold", "your profile is under review");
        }

        // ADR-079: a chip that was read answers the question whatever the traveller said about it.
        if (appChip is not null)
        {
            document.WithoutChip = false;
            document.ChipUnreadable = false;
        }

        // ADR-083: the chip was read in the passport step; it is not asked for again.
        StoredChipRead? stored = null;
        if (appChip is null && !document.WithoutChip && (stored = await StoredChipReadAsync(document.Id, cancellationToken)) is not null)
        {
            appChip = stored.Chip;
            printed = null;
        }

        personal = await TakeFromPassportAsync(traveller, document, personal, appChip, printed, cancellationToken);

        // ADR-075: a real capture is compared with the portrait in the chip, so it needs the chip and its DG2. ADR-079: for a
        // passport without a chip it is compared with the picture of the passport page, which an officer then looks at.
        var page = document.WithoutChip ? await photos.PageAsync(traveller.Id, document.Id, cancellationToken) : null;
        if (document.WithoutChip && page is null)
        {
            throw ServiceProblemException.Invalid("passport-page", "add a picture of the photo page of your passport first: an officer checks a passport without a chip");
        }

        if (capture is not null && !document.WithoutChip && appChip?.DataGroups.ContainsKey(2) != true)
        {
            throw ServiceProblemException.Invalid("chip", "read your passport chip first: the selfie is compared with the photo in the chip");
        }

        if (document.WithoutChip)
        {
            document.ChipStatus = document.ChipUnreadable ? ChipStatus.NotReadable : ChipStatus.NotPresent;
        }

        // FR-ID-011: on an active profile, the first verification of a new document is a continuity check, and a
        // requested change of name or nationality is what the new passport must show.
        var continuityCheck = traveller.Status == ProfileStatus.Active && !await DocumentVerifiedAsync(document.Id, cancellationToken);
        var expected = (continuityCheck ? await continuity.ProposedForAsync(traveller.Id, document.Id, cancellationToken) : null) ?? personal;
        var provider = capture is null ? kycProviders.For(expected.Nationality) : captureOptions.Registration(home.Country);
        var previous = continuityCheck ? await PreviousVerifiedDocumentAsync(traveller.Id, document.Id, cancellationToken) : null;

        // FR-BIO-002: only modalities the routed provider declares are sent; the others are recorded as not checked.
        var supported = additionalCaptures.Where(c => provider.Modalities.Contains(c.Modality)).ToList();
        IdentityVerificationResult result;
        byte[]? trustedPortrait = null;
        var checkedChip = capture is null ? null : await CheckChipAsync(accountId, document, appChip, traveller.Id, timeProvider.GetUtcNow(), cancellationToken, stored: stored);
        try
        {
            if (capture is not null)
            {
                await RefuseUsedCaptureAsync(capture, traveller.Id, cancellationToken);
            }

            var portrait = capture is null ? null : page ?? TrustedPortrait(document, appChip!);
            // The page picture stays with this country: it is never kept as the passport photo destinations receive.
            trustedPortrait = page is null ? portrait : null;
            result = capture is not null && portrait is null
                ? NotCompared(provider.Id, document)
                : await kyc.VerifyAsync(
                provider.Id,
                new IdentityVerificationRequest(traveller.Id.ToString("N"), document.DocumentType, document.IssuingCountry, DecryptNumber(document), expected.GivenNames, expected.Surname, expected.DateOfBirth, faceToken, supported,
                    previous is null ? null : new PreviousDocument(previous.DocumentType, previous.IssuingCountry, DecryptNumber(previous)), portrait, page is not null && portrait is not null),
                cancellationToken);
        }
        catch (ProviderUnavailableException)
        {
            // Outage, timeout or incomplete answer (FR-KYC-006): nothing is recorded as a result; the traveller retries.
            await vaultAudit.AppendAsync(new AuditEntry(accountId.ToString(), "profile.identity-provider-unavailable", AuditOutcomes.Failed, TargetType: nameof(Traveller), TargetId: traveller.Id.ToString(), Reason: provider.Id), cancellationToken);
            throw new ServiceProblemException(ProblemKind.Unavailable, "kyc-unavailable", "identity verification is unavailable right now; please try again later");
        }

        var now = timeProvider.GetUtcNow();
        if (capture is null && !document.WithoutChip)
        {
            // With a real capture the home service has already checked the chip itself.
            document.ChipStatus = Enum.TryParse<ChipStatus>(result.ChipStatus, out var chip) ? chip : ChipStatus.NotReadable;
        }

        var allPassed = true;
        foreach (var item in result.Evidence)
        {
            if (!Enum.TryParse<EvidenceKind>(item.Kind, out var kind) || !Enum.TryParse<EvidenceOutcome>(item.Outcome, out var outcome))
            {
                continue;
            }

            // FR-ID-015: VNTI performs Passive Authentication itself; a provider's own chip verdict is not evidence.
            if (kind == EvidenceKind.ChipPassiveAuthentication)
            {
                continue;
            }

            // Continuity is judged by the continuity rules, not as part of the KYC verdict.
            allPassed &= outcome == EvidenceOutcome.Passed || kind is EvidenceKind.InjectionDetection or EvidenceKind.IdentityContinuity;
            if (document.WithoutChip && kind == EvidenceKind.DocumentAuthenticity && outcome == EvidenceOutcome.Passed && traveller.Status == ProfileStatus.Active && !continuityCheck)
            {
                // ADR-079: the officer's check of this passport stands; a later automatic answer does not take its place.
                continue;
            }

            await session.SaveAsync(Evidence(kind, outcome, item.Confidence, item.Reference, item.Modality, item.Method, item.Quality, outcome == EvidenceOutcome.Passed ? null : EvidenceReasons.Known(item.ReasonCode)), cancellationToken);
        }

        foreach (var extra in additionalCaptures.Where(c => !supported.Contains(c) || !result.Evidence.Any(e => e.Modality == c.Modality)))
        {
            var kind = extra.Modality == BiometricModalities.Fingerprint ? EvidenceKind.FingerprintMatch : EvidenceKind.IrisMatch;
            await session.SaveAsync(Evidence(kind, EvidenceOutcome.NotChecked, null, supported.Contains(extra) ? "none" : "modality-not-offered", extra.Modality, null, null), cancellationToken);
        }

        // FR-BIO-008: a missing injection detection outcome is recorded as not checked, never as clear.
        if (!result.Evidence.Any(e => e.Kind == nameof(EvidenceKind.InjectionDetection)))
        {
            // ADR-075: a real provider that reports no injection outcome makes no claim, so the record is VNTI's own.
            await session.SaveAsync(capture is null
                ? Evidence(EvidenceKind.InjectionDetection, EvidenceOutcome.NotChecked, null, "none", null, null, null)
                : EvidenceRecord.Create(Guid.CreateVersion7(), traveller.Id, document.Id, EvidenceKind.InjectionDetection, EvidenceOutcome.NotChecked, null, VntiEvidence.HomeProvider, "not-reported-by-provider", now, now.AddDays(365)), cancellationToken);
        }

        EvidenceRecord Evidence(EvidenceKind kind, EvidenceOutcome outcome, decimal? confidence, string reference, string? modality, string? method, decimal? quality, string? reasonCode = null)
        {
            var record = EvidenceRecord.Create(Guid.CreateVersion7(), traveller.Id, document.Id, kind, outcome, confidence, provider.Id, reference, now, now.AddDays(365));
            record.Modality = modality;
            record.Method = method;
            record.Quality = quality;
            record.ReasonCode = reasonCode;
            record.ProcessingLocation = provider.ProcessingLocations.FirstOrDefault();
            record.AssuranceLevel = provider.AssuranceFor(kind.ToString());
            record.VettingCountry = home.Country;
            record.VettingBasis = traveller.VettingBasis ?? VettingBases.Home;
            return record;
        }

        // A chip read by the traveller's own app is preferred to one relayed by the KYC provider; both go through
        // the same Passive Authentication, so neither is trusted for its source.
        foreach (var record in checkedChip ?? await CheckChipAsync(accountId, document, appChip, traveller.Id, now, cancellationToken, document.WithoutChip ? null : result.Chip, stored))
        {
            await session.SaveAsync(record, cancellationToken);
        }

        if (capture is not null && !document.WithoutChip)
        {
            var genuine = ChipDocumentAuthenticity(document, traveller.Id, now);
            await session.SaveAsync(genuine, cancellationToken);
            allPassed &= genuine.Outcome == EvidenceOutcome.Passed || captureOptions.CompareUnverifiedChips;
        }

        allPassed &= document.ChipStatus != ChipStatus.Failed || (capture is not null && captureOptions.CompareUnverifiedChips);
        // ADR-063 (walkthrough item 6): what the traveller typed must be what the chip holds; a mismatch is refused.
        if (DataMatch(appChip ?? (document.WithoutChip ? null : result.Chip), expected, traveller.Id, document.Id, now) is { } match)
        {
            await session.SaveAsync(match, cancellationToken);
            allPassed &= match.Outcome != EvidenceOutcome.Failed;
        }
        else if (printed is not null)
        {
            var mrzMatch = PrintedMrzMatch(printed.Value, document, expected, traveller.Id, now);
            await session.SaveAsync(mrzMatch, cancellationToken);
            allPassed &= mrzMatch.Outcome != EvidenceOutcome.Failed;
        }
        if (continuityCheck)
        {
            var sameHolder = result.Evidence.FirstOrDefault(e => e.Kind == nameof(EvidenceKind.IdentityContinuity)) is { } link ? link.Outcome == nameof(EvidenceOutcome.Passed) : (bool?)null;
            await continuity.EvaluateAsync(traveller, personal, document, sameHolder, allPassed, IdentityLookupFor, cancellationToken);
        }
        else if (traveller.Status != ProfileStatus.Active)
        {
            // FR-ID-012 (ADR-030): exact identity lookup among this service's profiles, no biometric search.
            traveller.IdentityLookup = IdentityLookupFor(personal);
            var earlier = EarlierIdentityLookupFor(personal);
            var candidates = await session.Query<Traveller>()
                .Where(t => t.Id != traveller.Id && (t.IdentityLookup == traveller.IdentityLookup || t.IdentityLookup == earlier) && t.Status != ProfileStatus.Incomplete)
                .Select(t => t.Id)
                .ToListAsync(cancellationToken);
            await session.SaveAsync(EvidenceRecord.Create(Guid.CreateVersion7(), traveller.Id, null, EvidenceKind.Deduplication, candidates.Count == 0 ? EvidenceOutcome.Passed : EvidenceOutcome.Inconclusive, null, VntiEvidence.HomeProvider, $"identity-lookup candidates:{candidates.Count}", now, null), cancellationToken);
            foreach (var candidate in candidates)
            {
                await session.SaveAsync(DuplicateReview.Create(Guid.CreateVersion7(), traveller.Id, candidate, 1m, now), cancellationToken);
            }

            traveller.Status = candidates.Count > 0 ? ProfileStatus.DuplicateReview : !allPassed ? ProfileStatus.CorrectionRequired : document.WithoutChip ? ProfileStatus.DocumentReview : ProfileStatus.Active;
            if (allPassed && document.WithoutChip)
            {
                await OpenDocumentReviewAsync(traveller.Id, document.Id, now, cancellationToken);
            }
        }

        // ADR-086: a check that did not pass leaves the earlier one as it was; both are in the evidence officers see.
        if (allPassed)
        {
            traveller.IdentityCheckedAt = now;
            await RemoveChipReadsAsync(traveller.Id, document.Id, cancellationToken);
        }

        // ADR-076: the photos officers compare with the person.
        await photos.KeepAsync(traveller.Id, result with { Photos = PhotosOf(result, trustedPortrait) }, cancellationToken);
        traveller.UpdatedAt = now;
        await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "profile.identity-verified", allPassed ? AuditOutcomes.Succeeded : AuditOutcomes.Failed, TargetType: nameof(Traveller), TargetId: traveller.Id.ToString(), Reason: $"status {traveller.Status}"), cancellationToken);
        return await GetAsync(accountId, cancellationToken) with { CheckPassed = allPassed };
    }

    /// <summary>ADR-079: puts a passport without a chip in front of an officer. One open check per traveller.</summary>
    private async Task OpenDocumentReviewAsync(Guid travellerId, Guid documentId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        foreach (var open in await session.Query<DocumentReview>().Where(r => r.TravellerId == travellerId && r.Status == DocumentReviewStatus.Open).ToListAsync(cancellationToken))
        {
            open.Status = DocumentReviewStatus.Superseded;
            open.ResolvedAt = now;
        }

        // The partial unique index checks open reviews at statement time; flush the closed one first.
        await session.FlushAsync(cancellationToken);
        await session.SaveAsync(DocumentReview.Create(Guid.CreateVersion7(), travellerId, documentId, now), cancellationToken);
    }

    /// <summary>Passive Authentication, then the copy check on a chip the app read. Sets the document's chip state.</summary>
    private async Task<List<EvidenceRecord>> CheckChipAsync(Guid accountId, TravelDocument document, ChipReadData? appChip, Guid travellerId, DateTimeOffset now, CancellationToken cancellationToken, ChipReadData? providerChip = null, StoredChipRead? stored = null)
    {
        List<EvidenceRecord> records = [await PassiveAuthenticationAsync(document, appChip ?? providerChip, travellerId, now, cancellationToken)];

        // ADR-063 (walkthrough item 7): with DG14/DG15 covered by Passive Authentication, the home service's own Active and
        // Chip Authentication show the chip is not a copy. A failure fails the chip.
        if (appChip is not null && document.ChipStatus == ChipStatus.Verified && (stored is null ? JudgeAuthenticity(accountId, appChip) : stored.Authenticity) is { } judged)
        {
            var authenticity = AuthenticityRecord(judged, travellerId, document.Id, now);
            records.Add(authenticity);
            if (authenticity.Outcome == EvidenceOutcome.Failed)
            {
                document.ChipStatus = ChipStatus.Failed;
                document.ChipDetail = "chip authenticity check failed: possible copy";
            }
        }

        return records;
    }

    /// <summary>
    /// ADR-075: the portrait the issuing country signed, for the comparison with the live face. Null unless Passive
    /// Authentication covered this DG2 and the chip is not a copy: an unproven photo proves nothing. DG2 itself is not stored; the picture is (ADR-076).
    /// A test stack can compare with it all the same (<see cref="IdentityCaptureOptions.CompareUnverifiedChips"/>).
    /// </summary>
    private byte[]? TrustedPortrait(TravelDocument document, ChipReadData chip)
    {
        if (document.ChipStatus != ChipStatus.Verified && !captureOptions.CompareUnverifiedChips)
        {
            return null;
        }

        return Vnti.Mrtd.Lds.Dg2Face(Convert.FromBase64String(chip.DataGroups[2]))?.Image
            ?? throw ServiceProblemException.Invalid("chip", "the photo in the passport chip has a format that cannot be read");
    }

    /// <summary>The provider's pictures; for the passport photo, else the portrait the chip gave when a browser can show it.</summary>
    private static IdentityPhotos PhotosOf(IdentityVerificationResult result, byte[]? portrait) =>
        new(result.Photos?.Passport ?? (portrait is not null && FacePhotos.MediaTypeOf(portrait) is not null ? portrait : null), result.Photos?.Live);

    private static IdentityVerificationResult NotCompared(string provider, TravelDocument document)
    {
        var reason = $"not compared: the passport chip is {document.ChipStatus}";
        return new(provider, document.ChipStatus.ToString(),
        [
            new(nameof(EvidenceKind.Liveness), nameof(EvidenceOutcome.NotChecked), null, "none", BiometricModalities.Face, reason),
            new(nameof(EvidenceKind.FaceMatch), nameof(EvidenceOutcome.NotChecked), null, "none", BiometricModalities.Face, reason),
        ]);
    }

    /// <summary>
    /// ADR-075: with a real capture there is no provider that inspects the passport, so the authenticity of the document
    /// is what the home service proved itself from the chip: the issuing country's signature and, where the chip offers
    /// it, that the chip is not a copy (its own ChipAuthenticity evidence says whether that ran).
    /// </summary>
    private static EvidenceRecord ChipDocumentAuthenticity(TravelDocument document, Guid travellerId, DateTimeOffset now)
    {
        var outcome = document.ChipStatus switch
        {
            ChipStatus.Verified => EvidenceOutcome.Passed,
            ChipStatus.Failed => EvidenceOutcome.Failed,
            _ => EvidenceOutcome.NotChecked,
        };
        var record = EvidenceRecord.Create(Guid.CreateVersion7(), travellerId, document.Id, EvidenceKind.DocumentAuthenticity, outcome, null, VntiEvidence.HomeProvider, $"chip:{document.ChipStatus}", now, now.AddDays(365));
        record.Method = "from the passport chip: Passive Authentication and the chip copy check (ICAO Doc 9303 Part 11); the printed page was not inspected";
        record.ProcessingLocation = VntiEvidence.HomeProvider;
        return record;
    }

    /// <summary>One capture proves presence once. The provider deletes a judged session too; this holds when that failed.</summary>
    private async Task RefuseUsedCaptureAsync(FaceCaptureToken capture, Guid travellerId, CancellationToken cancellationToken)
    {
        if (await vault.Session.Query<EvidenceRecord>().AnyAsync(e => e.TravellerId == travellerId && e.ProviderReference == capture.TransactionId, cancellationToken))
        {
            throw ServiceProblemException.Conflict("face-used", "this selfie was already used: take a new one");
        }
    }

    /// <summary>
    /// ADR-063 (walkthrough item 14): before a trip clearance the traveller proves again, with a new capture, that they
    /// hold the verified passport. Only the provider's liveness and face match count; chip, continuity and the duplicate
    /// check are not repeated. The new evidence keeps the validity of the profile's current face match, so a re-check never
    /// extends the profile's verification. Passed is false when either check did not pass; Live is the new selfie (ADR-076).
    /// </summary>
    /// <param name="portraitDg2">ADR-075: DG2 (base64) of the verified passport, with a real capture. It must be the one the issuing country signed.</param>
    public async Task<(bool Passed, byte[]? Live)> RecheckIdentityAsync(Traveller traveller, string faceToken, CancellationToken cancellationToken, string? portraitDg2 = null)
    {
        if (string.IsNullOrWhiteSpace(faceToken) || faceToken.Length > 200)
        {
            throw ServiceProblemException.Invalid("faceToken", "a new face capture is required to get clearance");
        }

        var capture = captures.Check(traveller.AccountId, faceToken);
        var session = vault.Session;
        if (capture is not null)
        {
            // One request at a time per traveller, so a capture cannot be used by two at once.
            await session.LockAsync(traveller, LockMode.Upgrade, cancellationToken);
            await RefuseUsedCaptureAsync(capture, traveller.Id, cancellationToken);
        }

        var personal = ReadPersonal(traveller) ?? throw ServiceProblemException.Invalid("details", "add your personal details first");
        var document = await ActiveTravelDocumentAsync(traveller.Id, cancellationToken) ?? throw ServiceProblemException.Invalid("document", "add your passport first");
        var current = await session.Query<EvidenceRecord>()
            .Where(e => e.TravellerId == traveller.Id && e.DocumentId == document.Id && e.Kind == EvidenceKind.FaceMatch && e.Outcome == EvidenceOutcome.Passed)
            .OrderByDescending(e => e.ObservedAt).FirstOrDefaultAsync(cancellationToken)
            ?? throw ServiceProblemException.Conflict("identity-not-verified", "verify your identity in your profile first");

        var provider = capture is null ? kycProviders.For(personal.Nationality) : captureOptions.Registration(home.Country);
        // ADR-079: without a chip the comparison is with the page picture an officer accepted.
        var page = capture is not null && document.WithoutChip
            ? await photos.PageAsync(traveller.Id, document.Id, cancellationToken) ?? throw ServiceProblemException.Conflict("identity-not-verified", "add a picture of your passport page and verify your identity in your profile first")
            : null;
        var portrait = capture is null ? null : page ?? await SignedPortraitAsync(document, portraitDg2, cancellationToken);
        IdentityVerificationResult result;
        try
        {
            result = await kyc.VerifyAsync(provider.Id,
                new IdentityVerificationRequest(traveller.Id.ToString("N"), document.DocumentType, document.IssuingCountry, DecryptNumber(document), personal.GivenNames, personal.Surname, personal.DateOfBirth, faceToken, [], null, portrait, page is not null),
                cancellationToken);
        }
        catch (ProviderUnavailableException)
        {
            await vaultAudit.AppendAsync(new AuditEntry(traveller.AccountId.ToString(), "trip.identity-provider-unavailable", AuditOutcomes.Failed, TargetType: nameof(Traveller), TargetId: traveller.Id.ToString(), Reason: provider.Id), cancellationToken);
            throw new ServiceProblemException(ProblemKind.Unavailable, "kyc-unavailable", "identity verification is unavailable right now; please try again later");
        }

        var now = timeProvider.GetUtcNow();
        var passed = true;
        foreach (var kind in new[] { EvidenceKind.Liveness, EvidenceKind.FaceMatch })
        {
            var item = result.Evidence.FirstOrDefault(e => e.Kind == kind.ToString());
            var outcome = item is not null && Enum.TryParse<EvidenceOutcome>(item.Outcome, out var parsed) ? parsed : EvidenceOutcome.NotChecked;
            passed &= outcome == EvidenceOutcome.Passed;
            var record = EvidenceRecord.Create(Guid.CreateVersion7(), traveller.Id, document.Id, kind, outcome, item?.Confidence, provider.Id, item?.Reference ?? "none", now, current.ValidUntil);
            record.Method = "trip clearance re-check";
            record.ProcessingLocation = provider.ProcessingLocations.FirstOrDefault();
            record.AssuranceLevel = provider.AssuranceFor(kind.ToString());
            record.VettingCountry = home.Country;
            record.VettingBasis = traveller.VettingBasis ?? VettingBases.Home;
            await session.SaveAsync(record, cancellationToken);
        }

        var audit = new AuditEntry(traveller.AccountId.ToString(), "trip.identity-rechecked", passed ? AuditOutcomes.Succeeded : AuditOutcomes.Failed, TargetType: nameof(Traveller), TargetId: traveller.Id.ToString(), Reason: provider.Id);
        if (passed)
        {
            await vaultAudit.AppendAsync(session, audit, cancellationToken);
        }
        else
        {
            // The caller refuses the clearance, which rolls the transaction back: the failure is kept outside it.
            await vaultAudit.AppendAsync(audit, cancellationToken);
        }

        return (passed, passed ? result.Photos?.Live : null);
    }

    /// <summary>
    /// The portrait for a trip re-check: the DG2 the app kept from the chip, accepted only when it carries the hash in the
    /// security object stored at verification and that object still verifies (a revoked signer or CSCA stops it).
    /// </summary>
    private async Task<byte[]> SignedPortraitAsync(TravelDocument document, string? portraitDg2, CancellationToken cancellationToken)
    {
        var provenOnly = !captureOptions.CompareUnverifiedChips;
        if ((provenOnly && document.ChipStatus != ChipStatus.Verified) || document.ChipSod is not { } sod || DecryptChipDg1(document) is not { } dg1)
        {
            throw ServiceProblemException.Conflict("identity-not-verified", "read your passport chip and verify your identity in your profile first");
        }

        if (!AllowedGroup(2, portraitDg2, realCapture: true))
        {
            throw ServiceProblemException.Invalid("chip", "the photo from your passport chip is needed: read the chip again in your profile");
        }

        byte[] dg2;
        try
        {
            dg2 = Convert.FromBase64String(portraitDg2!);
        }
        catch (FormatException)
        {
            throw ServiceProblemException.Invalid("chip", "the photo from the passport chip is not base64");
        }

        var anchors = ChipTrustMaterial.From(await trustStore.ActiveForAsync(document.IssuingCountry, cancellationToken));
        var pa = PassiveAuthenticator.Verify(Convert.FromBase64String(sod), new Dictionary<int, byte[]> { [1] = Convert.FromBase64String(dg1), [2] = dg2 }, anchors, timeProvider.GetUtcNow(), DecryptNumber(document));
        foreach (var anchor in anchors)
        {
            anchor.Certificate.Dispose();
        }

        if (provenOnly && pa.Outcome != PassiveAuthenticationOutcome.Passed)
        {
            throw ServiceProblemException.Invalid("chip", "the photo does not verify against your passport: read the chip again in your profile");
        }

        return Vnti.Mrtd.Lds.Dg2Face(dg2)?.Image ?? throw ServiceProblemException.Invalid("chip", "the photo in the passport chip has a format that cannot be read");
    }

    /// <summary>Keyed HMAC of the normalised identity (FR-ID-012): the same person registering twice here matches exactly.</summary>
    /// <remarks>ADR-083: the words of the name are sorted, so it does not matter where the name was divided or which part came first.</remarks>
    public string IdentityLookupFor(PersonalDetails personal) =>
        protector.Lookup(string.Join('|', "name", string.Join(' ', Normalise(personal.FullName).Split(' ').Order(StringComparer.Ordinal)), personal.DateOfBirth.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), personal.Nationality.ToUpperInvariant()));

    /// <summary>The lookup of profiles verified before ADR-083, with surname and given names apart.</summary>
    private string EarlierIdentityLookupFor(PersonalDetails personal) =>
        protector.Lookup(string.Join('|', Normalise(personal.Surname), Normalise(personal.GivenNames), personal.DateOfBirth.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), personal.Nationality.ToUpperInvariant()));

    private static string Normalise(string name) => string.Join(' ', name.ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Who may register here (ADR-030/031): this country's nationals, and nationals of non-member countries who declare
    /// that this is the member country they visited last. A member country's nationals register with their own country.
    /// </summary>
    /// <summary>
    /// ADR-061 decision 1: checks the declared residence permit against this country's register. Valid: the number is
    /// kept encrypted with the register's expiry, and the result is kept as evidence. Anything else refuses the
    /// declaration; when the register cannot be reached nothing is stored and the traveller tries again.
    /// </summary>
    private async Task CheckResidencePermitAsync(Guid accountId, Traveller traveller, string permit, PersonalDetails details, CancellationToken cancellationToken)
    {
        if (permit.Length is < 4 or > 30 || !permit.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            throw ServiceProblemException.Invalid("residencePermitNumber", "the residence permit number has 4 to 30 letters, digits or hyphens");
        }

        ResidencePermitCheck check;
        try
        {
            check = await residencePermits.CheckAsync(new ResidencePermitQuery(permit, traveller.Nationality!, details.DateOfBirth, details.Surname.Trim().ToUpperInvariant()), cancellationToken);
        }
        catch (ProviderUnavailableException)
        {
            await vaultAudit.AppendAsync(new AuditEntry(accountId.ToString(), "profile.residence-register-unavailable", AuditOutcomes.Failed, home.Country, TargetType: nameof(Traveller), TargetId: traveller.Id.ToString()), cancellationToken);
            throw new ServiceProblemException(ProblemKind.Unavailable, "residence-register-unavailable", $"the residence permit register of {home.Country} cannot be reached right now; please try again later");
        }

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var valid = check.Result == ResidencePermitResults.Valid && check.ValidUntil is { } until && until >= today;
        if (!valid)
        {
            // Kept outside the transaction, which the refusal rolls back.
            await vaultAudit.AppendAsync(new AuditEntry(accountId.ToString(), "profile.residence-refused", AuditOutcomes.Failed, home.Country, TargetType: nameof(Traveller), TargetId: traveller.Id.ToString(), Reason: check.Result), cancellationToken);
            throw ServiceProblemException.Invalid("residencePermitNumber", check.Result switch
            {
                ResidencePermitResults.Expired => $"{home.Country}'s register shows this residence permit as expired",
                ResidencePermitResults.Revoked => $"{home.Country}'s register shows this residence permit as cancelled",
                ResidencePermitResults.Mismatch => $"the residence permit does not match your name, date of birth or nationality in {home.Country}'s register",
                _ => $"{home.Country}'s register has no residence permit with this number",
            });
        }

        await vaultAudit.AppendAsync(vault.Session, new AuditEntry(accountId.ToString(), "profile.residence-confirmed", AuditOutcomes.Succeeded, home.Country, TargetType: nameof(Traveller), TargetId: traveller.Id.ToString(), Reason: check.Reference), cancellationToken);
        var now = timeProvider.GetUtcNow();
        traveller.ResidencePermitProtected = protector.Protect(permit);
        traveller.ResidenceValidUntil = check.ValidUntil;
        var evidence = EvidenceRecord.Create(Guid.CreateVersion7(), traveller.Id, null, EvidenceKind.ResidencePermit, EvidenceOutcome.Passed, null, AdapterIds.ResidencePermits, check.Reference, now,
            new DateTimeOffset(check.ValidUntil!.Value.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero));
        evidence.Method = "register lookup: permit number, nationality, date of birth, surname";
        evidence.ProcessingLocation = home.Country;
        evidence.VettingCountry = home.Country;
        evidence.VettingBasis = VettingBases.Resident;
        await vault.Session.SaveAsync(evidence, cancellationToken);
    }

    private async Task<string> VettingBasisAsync(Traveller traveller, bool? declaresLatestVisit, bool? firstVisit, bool resident, CancellationToken cancellationToken)
    {
        var nationality = traveller.Nationality!;
        if (nationality == home.NationalityCode)
        {
            return VettingBases.Home;
        }

        var members = (await catalogue.CountryProfilesAsync(cancellationToken)).Where(p => p.NationalityCode is not null).Select(p => p.NationalityCode!).ToHashSet(StringComparer.Ordinal);
        if (members.Contains(nationality))
        {
            throw ServiceProblemException.Invalid("nationality", "nationals of a member country register with their own country's traveller service");
        }

        if (resident)
        {
            // ADR-061: a residence permit from this country comes before any visit declaration.
            return declaresLatestVisit == true || firstVisit == true
                ? throw ServiceProblemException.Invalid("residencePermitNumber", $"choose one: you live in {home.Country} with a residence permit, or you visit it")
                : VettingBases.Resident;
        }

        return (declaresLatestVisit, firstVisit) switch
        {
            (true, true) => throw ServiceProblemException.Invalid("firstVisit", "choose one: this is the member country you visited last, or the one you will visit first"),
            (true, _) => VettingBases.Visited,
            (_, true) => VettingBases.FirstVisit,
            // ADR-063 (walkthrough item 15): no question asked. Without a residence permit the traveller is partially
            // verified (ADR-061) until a border confirms them in person; this country's own confirmation makes it visited.
            _ => traveller.VettingBasis == VettingBases.Visited
                 || await vault.Session.Query<InPersonConfirmation>().AnyAsync(c => c.TravellerId == traveller.Id && c.Country == home.Country, cancellationToken)
                ? VettingBases.Visited
                : VettingBases.FirstVisit,
        };
    }

    /// <summary>
    /// A member's border recorded the first entry on an authorisation that was partially verified. ADR-061 decision 5:
    /// the home service keeps "confirmed in person by that country on that date". ADR-034 decision 5: for a first-time
    /// visitor whose entry was to this service's country, the basis also becomes visited.
    /// </summary>
    public async Task RecordFirstEntryAsync(string sender, FirstEntryRecordedV1 entry, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var draft = await session.GetAsync<DestinationDraft>(entry.DraftId, cancellationToken);
        if (draft is null || Deployments.Node(draft.Destination) != sender || !string.Equals(draft.Destination, entry.Country, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"{sender} may not report an entry for draft {entry.DraftId}.");
        }

        var traveller = await session.GetAsync<Traveller>(draft.TravellerId, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (traveller is null)
        {
            return;
        }

        // ADR-061 decision 5: the fact "confirmed in person by <country> on <date>", once per country (the first entry counts).
        var country = entry.Country.ToUpperInvariant();
        if (!await session.Query<InPersonConfirmation>().AnyAsync(c => c.TravellerId == traveller.Id && c.Country == country, cancellationToken))
        {
            await session.SaveAsync(InPersonConfirmation.Create(Guid.CreateVersion7(), traveller.Id, country, entry.EnteredAt, draft.Id, timeProvider.GetUtcNow()), cancellationToken);
            await vaultAudit.AppendAsync(session, new AuditEntry(sender, "profile.confirmed-in-person", AuditOutcomes.Succeeded, home.Country,
                TargetType: nameof(Traveller), TargetId: traveller.Id.ToString(), Reason: $"entry to {country} at {entry.EnteredAt:O}"), cancellationToken);
        }

        if (traveller.VettingBasis != VettingBases.FirstVisit)
        {
            return;
        }

        var upgrade = string.Equals(entry.Country, home.Country, StringComparison.OrdinalIgnoreCase);
        if (upgrade)
        {
            traveller.VettingBasis = VettingBases.Visited;
            traveller.UpdatedAt = timeProvider.GetUtcNow();
        }

        await vaultAudit.AppendAsync(session, new AuditEntry(sender, upgrade ? "profile.first-visit-completed" : "profile.first-entry-elsewhere", AuditOutcomes.Succeeded,
            TargetType: nameof(Traveller), TargetId: traveller.Id.ToString(), Reason: $"entry to {entry.Country} at {entry.EnteredAt:O}"), cancellationToken);
    }

    private async Task<TravelDocument?> PreviousVerifiedDocumentAsync(Guid travellerId, Guid currentDocumentId, CancellationToken cancellationToken)
    {
        var verified = await vault.Session.Query<EvidenceRecord>()
            .Where(e => e.TravellerId == travellerId && e.Kind == EvidenceKind.FaceMatch && e.DocumentId != null && e.DocumentId != currentDocumentId)
            .OrderByDescending(e => e.ObservedAt)
            .Select(e => e.DocumentId)
            .FirstOrDefaultAsync(cancellationToken);
        return verified is { } id ? await vault.Session.GetAsync<TravelDocument>(id, cancellationToken) : null;
    }

    /// <summary>Whether a document already went through identity verification (a face match was recorded for it).</summary>
    public Task<bool> DocumentVerifiedAsync(Guid documentId, CancellationToken cancellationToken) =>
        vault.Session.Query<EvidenceRecord>().AnyAsync(e => e.DocumentId == documentId && e.Kind == EvidenceKind.FaceMatch, cancellationToken);

    /// <summary>The traveller asks to carry the profile over to a new passport with a changed name or nationality (FR-ID-011).</summary>
    public async Task<ContinuityView> RequestContinuityAsync(Guid accountId, ContinuityRequestInput input, CancellationToken cancellationToken)
    {
        var traveller = await GetTravellerAsync(accountId, cancellationToken);
        await vault.Session.LockAsync(traveller, LockMode.Upgrade, cancellationToken);
        var personal = ReadPersonal(traveller) ?? throw ServiceProblemException.Invalid("details", "add your personal details first");
        var document = await ActiveTravelDocumentAsync(traveller.Id, cancellationToken) ?? throw ServiceProblemException.Invalid("document", "add your new passport first");
        if (!string.IsNullOrWhiteSpace(input.FullName))
        {
            // ADR-083: the new passport divides the name where its chip was read.
            var names = (ChipHolder(document) is { } holder ? PassportNames.Fit(holder, input.FullName) : null) ?? PassportNames.Split(input.FullName, (personal.GivenNames, personal.Surname));
            input = input with { GivenNames = names.GivenNames, Surname = names.Surname };
        }

        return await continuity.RequestAsync(traveller, personal, document, await DocumentVerifiedAsync(document.Id, cancellationToken), input, cancellationToken);
    }

    public async Task<IReadOnlyList<ContinuityView>> ContinuityCasesAsync(Guid accountId, CancellationToken cancellationToken) =>
        await continuity.ListAsync((await GetTravellerAsync(accountId, cancellationToken)).Id, cancellationToken);

    public async Task WithdrawContinuityAsync(Guid accountId, CancellationToken cancellationToken) =>
        await continuity.WithdrawAsync(await GetTravellerAsync(accountId, cancellationToken), cancellationToken);

    /// <summary>Continuity cases for platform reviewers, with the details, document and photos they need.</summary>
    public async Task<IReadOnlyList<ContinuityReviewView>> ContinuityReviewAsync(bool openOnly, string actor, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var cases = await continuity.ReviewCasesAsync(openOnly, cancellationToken);
        var faces = await photos.ListAsync(cases.Select(c => c.TravellerId).Distinct().ToList(), cancellationToken);
        var views = new List<ContinuityReviewView>();
        foreach (var c in cases)
        {
            var traveller = await session.GetAsync<Traveller>(c.TravellerId, cancellationToken);
            var document = await session.GetAsync<TravelDocument>(c.DocumentId, cancellationToken);
            views.Add(new ContinuityReviewView(c.Id, c.TravellerId, c.Change, c.Status, c.Reason, ReadPersonal(traveller), continuity.Proposed(c), document is null ? null : ToView(document), (c.Findings ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries), c.CreatedAt, c.ResolvedBy, c.DecisionNote, faces[c.TravellerId].ToList()));
        }

        await vaultAudit.AppendAsync(session, new AuditEntry(actor, "continuity.review-listed", AuditOutcomes.Succeeded, Reason: $"cases {views.Count}", Purpose: "identity-continuity"), cancellationToken);
        return views;
    }

    public Task DecideContinuityAsync(Guid caseId, bool approve, string note, string actor, CancellationToken cancellationToken) =>
        continuity.DecideAsync(caseId, approve, note, actor, ReadPersonal, cancellationToken);

    public DocumentView ToView(TravelDocument d)
    {
        var number = DecryptNumber(d);
        var masked = number.Length <= 3 ? number : new string('*', number.Length - 3) + number[^3..];
        return new(d.Id, d.DocumentType, d.IssuingCountry, masked, d.ExpiresOn, d.Status, d.ChipStatus, d.AddedAt, WithoutChip: d.WithoutChip, ChipUnreadable: d.ChipUnreadable);
    }
}
