namespace Vnti.Wallet.Core.Forms;

/// <summary>
/// The first screen's choice (ADR-051 decision 1, ADR-078). A citizen of a member country keeps the profile with that
/// country; anyone else also names the member country they are applying to. Nothing continues before the choice is complete.
/// </summary>
public sealed record NationalityChoice(string? Nationality, string? ApplyingTo)
{
    /// <summary>The nationality value of a traveller whose country is not a member.</summary>
    public const string Other = "OTHER";

    public static NationalityChoice None { get; } = new(null, null);

    public bool AsksWhereToApply => Nationality == Other;

    /// <summary>The member country that keeps the profile, or null while the choice is incomplete.</summary>
    public string? HomeCountry => AsksWhereToApply ? ApplyingTo : Nationality;

    public bool IsComplete => !string.IsNullOrEmpty(HomeCountry);

    /// <summary>A newly selected nationality; a country chosen for an earlier one does not carry over.</summary>
    public static NationalityChoice Of(string? nationality) => new(nationality, null);
}
