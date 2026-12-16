using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// A name variant of a traveller (FR-ID-005): the name in another script, an alias or a former name,
/// with the transliteration scheme when the traveller states one. Self-declared, encrypted in the vault.
/// The profile's primary name stays the Latin form used on the travel document.
/// </summary>
public class TravellerName
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual string Script { get; protected set; } = string.Empty;
    public virtual string Purpose { get; protected set; } = string.Empty;
    public virtual string GivenNamesProtected { get; protected set; } = string.Empty;
    public virtual string SurnameProtected { get; protected set; } = string.Empty;
    public virtual string? TransliterationScheme { get; protected set; }
    public virtual DateTimeOffset AddedAt { get; protected set; }

    protected TravellerName()
    {
    }

    public static TravellerName Create(Guid id, Guid travellerId, string script, string purpose, string givenNamesProtected, string surnameProtected, string? transliterationScheme, DateTimeOffset now) => new()
    {
        Id = id,
        TravellerId = travellerId,
        Script = script,
        Purpose = purpose,
        GivenNamesProtected = givenNamesProtected,
        SurnameProtected = surnameProtected,
        TransliterationScheme = transliterationScheme,
        AddedAt = now,
    };
}
