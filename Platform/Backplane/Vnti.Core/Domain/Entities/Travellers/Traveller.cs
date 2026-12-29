using Vnti.Core.Domain.Contracts;
using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// The reusable traveller profile in the home service vault. Id is the VNTI Traveller ID: random, not
/// derived from any personal data (FR-ID-003). Personal fields are encrypted at field level.
/// </summary>
public class Traveller : ISearchable
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid AccountId { get; protected set; }
    public virtual ProfileStatus Status { get; set; }
    public virtual string? GivenNamesProtected { get; set; }
    public virtual string? SurnameProtected { get; set; }
    public virtual string? DateOfBirthProtected { get; set; }
    public virtual string? Nationality { get; set; }

    /// <summary>
    /// ADR-063 (walkthrough item 2): the nationality chosen when the account was created (alpha-3). The personal
    /// details keep it; only identity continuity with a new passport changes it. Null for accounts made before.
    /// </summary>
    public virtual string? RegisteredNationality { get; set; }

    /// <summary>
    /// Keyed HMAC of the normalised surname, given names, date of birth and nationality (FR-ID-012, ADR-030): an exact
    /// match with another profile of this home service holds activation for a reviewer. No biometric gallery.
    /// </summary>
    public virtual string? IdentityLookup { get; set; }

    /// <summary>Why this home service vets the traveller (ADR-030/031): "home" for its own nationals, "visited" for a non-member national.</summary>
    public virtual string? VettingBasis { get; set; }

    /// <summary>Employer or sponsoring organisation (ADR-028), encrypted JSON; sent only where a product asks for it.</summary>
    public virtual string? EmployerProtected { get; set; }
    public virtual DateTimeOffset? EmployerUpdatedAt { get; set; }

    /// <summary>ADR-051 decision 6: postal address and phone, encrypted JSON; sent only where a service asks for them.</summary>
    public virtual string? ContactProtected { get; set; }

    /// <summary>ADR-061: the residence permit number this country's register confirmed, encrypted (basis resident).</summary>
    public virtual string? ResidencePermitProtected { get; set; }

    /// <summary>ADR-061 decision 3: the permit's expiry as the register gave it; caps this country's approval.</summary>
    public virtual DateOnly? ResidenceValidUntil { get; set; }

    /// <summary>ADR-086: when the last complete identity check passed (passport and live face).</summary>
    public virtual DateTimeOffset? IdentityCheckedAt { get; set; }

    /// <summary>ADR-086: when an application or a renewal last used that check. The next one needs a check made after it.</summary>
    public virtual DateTimeOffset? IdentityUsedAt { get; set; }

    /// <summary>Language for notifications (FR-NOT-002); the portal language the traveller last chose.</summary>
    public virtual string PreferredLanguage { get; set; } = "en";
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected Traveller()
    {
    }

    public static Traveller Create(Guid id, Guid accountId, string preferredLanguage, DateTimeOffset now) => new()
    {
        Id = id,
        AccountId = accountId,
        PreferredLanguage = preferredLanguage,
        Status = ProfileStatus.Incomplete,
        CreatedAt = now,
        UpdatedAt = now,
    };
}
