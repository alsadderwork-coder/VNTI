using System.Text.Json;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Providers;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Security.Chip;
using Vnti.Infra.Services.Audit;

namespace Vnti.Infra.Services.Travellers;

/// <summary>The traveller's details as typed: the name in one field, or in its parts (demo accounts, other clients).</summary>
public sealed record PersonalInput(string? FullName, string? GivenNames, string? Surname, DateOnly DateOfBirth, string? Nationality, bool? DeclaresLatestVisit = null, bool? FirstVisit = null, string? ResidencePermitNumber = null);

/// <summary>
/// ADR-083: the passport step. The chip is read once, apart from the live face check. The passport gives the name, date of
/// birth, number, issuing country and expiry date; the traveller types none of them.
/// </summary>
public sealed partial class SvcProfile
{
    /// <summary>How long a chip read waits for the identity check. After that the chip is read again.</summary>
    public static readonly TimeSpan ChipReadLifetime = TimeSpan.FromDays(30);

    private sealed record StoredChipRead(ChipReadData Chip, ChipAuthenticityResult? Authenticity);

    /// <summary>
    /// Takes over the passport the phone read. The clone check is judged now, while its challenge is valid; Passive
    /// Authentication runs now and again at the identity check, with the certificates of that day.
    /// </summary>
    public async Task<ProfileView> ReadPassportAsync(Guid accountId, ChipReadData chip, CancellationToken cancellationToken)
    {
        CheckChipInput(chip, withPortrait: true);
        var traveller = await GetTravellerAsync(accountId, cancellationToken);
        var session = vault.Session;
        await session.LockAsync(traveller, LockMode.Upgrade, cancellationToken);
        await session.RefreshAsync(traveller, cancellationToken);
        if (!BeforeIdentityCheck(traveller) && traveller.Status != ProfileStatus.Active)
        {
            throw ServiceProblemException.Conflict("on-hold", "your profile is under review");
        }

        var now = timeProvider.GetUtcNow();
        var (holder, mrz) = ReadHolder(chip, DateOnly.FromDateTime(now.UtcDateTime));
        var before = BeforeIdentityCheck(traveller);
        if (before && (traveller.RegisteredNationality ?? traveller.Nationality) is { } registered && registered != holder.Nationality)
        {
            throw ServiceProblemException.Invalid("passport-nationality", $"this passport is of a national of {holder.Nationality}, but you chose {registered} when you created your account");
        }

        var number = new string([.. mrz.DocumentNumber.Where(char.IsLetterOrDigit)]);
        var issuing = MrzHolderCheck.Country(mrz.IssuingState);
        var lookup = protector.Lookup(number);
        var document = await ActiveTravelDocumentAsync(traveller.Id, cancellationToken);
        if (document?.NumberLookup == lookup && !before && await DocumentVerifiedAsync(document.Id, cancellationToken))
        {
            // The passport in use, read again: nothing changes here (the phone keeps its photo for trips).
            return await GetAsync(accountId, cancellationToken);
        }

        // Judged before anything is written: the refusal is recorded in its own transaction, which must not wait for this one.
        var read = new StoredChipRead(chip, JudgeAuthenticity(accountId, chip));
        var judged = TravelDocument.Create(Guid.CreateVersion7(), traveller.Id, Core.Services.Identity.DocumentTypes.Passport, issuing, protector.Protect(number), lookup, mrz.DateOfExpiry, now);
        _ = await CheckChipAsync(accountId, judged, chip, traveller.Id, now, cancellationToken, stored: read);
        if ((judged.ChipStatus == ChipStatus.Failed || read.Authenticity?.Outcome == nameof(EvidenceOutcome.Failed)) && !captureOptions.CompareUnverifiedChips)
        {
            await vaultAudit.AppendAsync(new AuditEntry(accountId.ToString(), "profile.passport-chip-refused", AuditOutcomes.Failed, TargetType: nameof(Traveller), TargetId: traveller.Id.ToString(), Reason: judged.ChipDetail), cancellationToken);
            throw ServiceProblemException.Invalid("chip-refused", "the passport chip did not pass the check of its signature");
        }

        if (document is null || document.NumberLookup != lookup || document.IssuingCountry != issuing)
        {
            await AddDocumentAsync(accountId, new DocumentInput(Core.Services.Identity.DocumentTypes.Passport, issuing, number, mrz.DateOfExpiry), cancellationToken);
            document = (await ActiveTravelDocumentAsync(traveller.Id, cancellationToken))!;
        }
        else
        {
            document.ExpiresOn = mrz.DateOfExpiry > DateOnly.FromDateTime(now.UtcDateTime) ? mrz.DateOfExpiry : throw ServiceProblemException.Invalid("expired", "the document has expired");
            document.WithoutChip = false;
            document.ChipUnreadable = false;
            await photos.RemovePageAsync(traveller.Id, document.Id, cancellationToken);
        }

        _ = await CheckChipAsync(accountId, document, chip, traveller.Id, now, cancellationToken, stored: read);
        if (before)
        {
            var current = ReadPersonal(traveller);
            // A name the traveller wrote is kept only where the chip had no room for the whole name.
            var (givenNames, surname) = (current is not null && holder.NamesFull ? PassportNames.Fit(holder, current.FullName) : null) ?? (mrz.GivenNames, mrz.Surname);
            var permit = traveller.VettingBasis == VettingBases.Resident ? protector.UnprotectOptional(traveller.ResidencePermitProtected) : null;
            await UpdatePersonalAsync(accountId, new PersonalDetails(givenNames, surname, mrz.DateOfBirth, holder.Nationality, ResidencePermitNumber: permit), cancellationToken);
        }

        await RemoveChipReadsAsync(traveller.Id, document.Id, cancellationToken);
        var kept = captureOptions.Enabled ? chip : chip with { DataGroups = chip.DataGroups.Where(g => g.Key != 2).ToDictionary(g => g.Key, g => g.Value) };
        await session.SaveAsync(PassportChipRead.Create(document.Id, traveller.Id, protector.Protect(JsonSerializer.Serialize(read with { Chip = kept })), now), cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "profile.passport-chip-read", AuditOutcomes.Succeeded, TargetType: nameof(TravelDocument), TargetId: document.Id.ToString(), Reason: document.ChipDetail), cancellationToken);
        await session.FlushAsync(cancellationToken);
        return await GetAsync(accountId, cancellationToken);
    }

    /// <summary>ADR-083: the typed name in its parts; a name with the words already on the profile keeps its division.</summary>
    public static PersonalDetails Named(PersonalInput input, PersonalDetails? current)
    {
        ArgumentNullException.ThrowIfNull(input);
        var (givenNames, surname) = string.IsNullOrWhiteSpace(input.FullName)
            ? (input.GivenNames ?? string.Empty, input.Surname ?? string.Empty)
            : PassportNames.Split(input.FullName, current is null ? null : (current.GivenNames, current.Surname));
        return new PersonalDetails(givenNames, surname, input.DateOfBirth, input.Nationality ?? string.Empty, input.DeclaresLatestVisit, input.FirstVisit, input.ResidencePermitNumber);
    }

    public async Task UpdatePersonalAsync(Guid accountId, PersonalInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (string.IsNullOrWhiteSpace(input.FullName) && string.IsNullOrWhiteSpace(input.GivenNames))
        {
            throw ServiceProblemException.Invalid("details", "the name as written in the passport is required");
        }

        await UpdatePersonalAsync(accountId, Named(input, ReadPersonal(await GetTravellerAsync(accountId, cancellationToken))), cancellationToken);
    }

    /// <summary>Removes chip reads whose identity check never came. Run by the home jobs worker.</summary>
    public async Task<int> PurgeChipReadsAsync(CancellationToken cancellationToken)
    {
        var cutoff = timeProvider.GetUtcNow() - ChipReadLifetime;
        return await vault.Session.Query<PassportChipRead>().Where(r => r.ReadAt < cutoff).DeleteAsync(cancellationToken);
    }

    /// <summary>
    /// The face on the picture of the passport page, as the country's face service cuts it out, for the traveller to see
    /// before the selfie. Unavailable is true when no service answered; a null face with an answer means it found none.
    /// </summary>
    public async Task<(bool Unavailable, byte[]? Face)> PageFaceAsync(byte[] page, CancellationToken cancellationToken)
    {
        if (!captureOptions.Enabled)
        {
            return (true, null);
        }

        try
        {
            return (false, await kyc.PortraitAsync(captureOptions.Registration(home.Country).Id, page, cancellationToken));
        }
        catch (ProviderUnavailableException)
        {
            return (true, null);
        }
    }

    public async Task<byte[]> PageFaceAsync(Guid accountId, Guid documentId, CancellationToken cancellationToken)
    {
        var traveller = await GetTravellerAsync(accountId, cancellationToken);
        var page = await photos.PageAsync(traveller.Id, documentId, cancellationToken) ?? throw ServiceProblemException.NotFound("picture");
        return (await PageFaceAsync(page, cancellationToken)).Face ?? throw ServiceProblemException.NotFound("photo");
    }

    /// <summary>The chip evidence a test stack shows but does not hold against the traveller (<see cref="Settings.IdentityCaptureOptions.CompareUnverifiedChips"/>).</summary>
    private bool IsInformative(EvidenceRecord evidence) =>
        captureOptions.CompareUnverifiedChips
        && evidence.Provider == VntiEvidence.HomeProvider
        && evidence.Outcome != EvidenceOutcome.Passed
        && evidence.Kind is EvidenceKind.ChipPassiveAuthentication or EvidenceKind.ChipAuthenticity or EvidenceKind.DocumentAuthenticity;

    /// <summary>
    /// Before the identity check, what the passport says takes the place of what was derived from the typed details: where
    /// the name divides, and the issuing country. A name the passport does not show stays as typed and fails the comparison.
    /// </summary>
    private async Task<PersonalDetails> TakeFromPassportAsync(Traveller traveller, TravelDocument document, PersonalDetails personal, ChipReadData? chip, (Vnti.Mrtd.MrzData Data, string Text)? printed, CancellationToken cancellationToken)
    {
        var holder = printed is { } zone ? MrzHolderCheck.Read(zone.Text) : chip is null ? null : TryHolder(chip);
        if (holder is null || !BeforeIdentityCheck(traveller))
        {
            return personal;
        }

        if (printed is { } lines && MrzHolderCheck.Country(lines.Data.IssuingState) is { Length: 3 } issuing && issuing != document.IssuingCountry)
        {
            if (await RegisteredToAnotherAsync(traveller, document.DocumentType, issuing, document.NumberLookup, cancellationToken))
            {
                throw AlreadyRegistered(document.DocumentType);
            }

            document.IssuingCountry = issuing;
        }

        if (PassportNames.Fit(holder, personal.FullName) is not { } names || names == (personal.GivenNames, personal.Surname))
        {
            return personal;
        }

        traveller.GivenNamesProtected = protector.Protect(names.GivenNames);
        traveller.SurnameProtected = protector.Protect(names.Surname);
        return personal with { GivenNames = names.GivenNames, Surname = names.Surname };
    }

    private async Task<StoredChipRead?> StoredChipReadAsync(Guid documentId, CancellationToken cancellationToken) =>
        await vault.Session.GetAsync<PassportChipRead>(documentId, cancellationToken) is { } row
            ? JsonSerializer.Deserialize<StoredChipRead>(protector.Unprotect(row.DataProtected))
            : null;

    private async Task RemoveChipReadsAsync(Guid travellerId, Guid documentId, CancellationToken cancellationToken)
    {
        if (await vault.Session.Query<PassportChipRead>().SingleOrDefaultAsync(r => r.Id == documentId && r.TravellerId == travellerId, cancellationToken) is { } row)
        {
            await vault.Session.DeleteAsync(row, cancellationToken);
            await vault.Session.FlushAsync(cancellationToken);
        }
    }

    /// <summary>The holder in the DG1 stored with the document; null when no chip was read.</summary>
    private MrzHolder? ChipHolder(TravelDocument document) =>
        DecryptChipDg1(document) is { } dg1 ? MrzHolderCheck.Read(Dg1.Mrz(Convert.FromBase64String(dg1))) : null;

    private static MrzHolder? TryHolder(ChipReadData chip)
    {
        try
        {
            return MrzHolderCheck.Read(Dg1.Mrz(Convert.FromBase64String(chip.DataGroups.GetValueOrDefault(1) ?? string.Empty)));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static (MrzHolder Holder, Vnti.Mrtd.MrzData Mrz) ReadHolder(ChipReadData chip, DateOnly today)
    {
        try
        {
            var text = Dg1.Mrz(Convert.FromBase64String(chip.DataGroups[1]));
            if (MrzHolderCheck.Read(text) is { } holder && Vnti.Mrtd.Mrz.ParseTd3(text!, today) is { } mrz)
            {
                return (holder, mrz);
            }
        }
        catch (FormatException)
        {
            // Reported below.
        }

        throw ServiceProblemException.Invalid("chip", "the chip holds no passport data that can be read");
    }

    /// <summary>
    /// ADR-027: the app sends EF.SOD and DG1. ADR-075: DG2, the photo, only for a comparison with a real capture. ADR-063:
    /// DG14 and DG15 hold the chip's public keys for the authenticity check; no other group leaves the phone.
    /// </summary>
    private static void CheckChipInput(ChipReadData? chip, bool withPortrait)
    {
        if (chip is not null
            && (chip.Sod is not { Length: > 0 and <= MaxSodBase64 }
                || !chip.DataGroups.TryGetValue(1, out var dg1)
                || dg1 is not { Length: > 0 and <= MaxDg1Base64 }
                || chip.DataGroups.Any(g => !AllowedGroup(g.Key, g.Value, withPortrait))))
        {
            throw ServiceProblemException.Invalid("chip", withPortrait
                ? "chip data is EF.SOD, DG1, DG2 and optionally DG14 and DG15"
                : "chip data is EF.SOD, DG1 and optionally DG14 and DG15");
        }
    }
}
