using System.Globalization;

namespace Vnti.Wallet.Core.Forms;

/// <summary>
/// What the app checks in a form before it calls a service (ADR-078). Each rule returns the sentence shown under the
/// field, or null when the value is acceptable. The services check everything again; these rules only save the traveller
/// a refused request.
/// </summary>
public static class FieldRules
{
    /// <summary>The home service's rule for travellers (PasswordHasher.CheckPolicy, ADR-079); the minimum goes back to 15 before deployment.</summary>
    public const int MinimumPasswordLength = 8;
    public const int MaximumPasswordLength = 128;

    public static string? Required(string? value, string message) => string.IsNullOrWhiteSpace(value) ? message : null;

    public static string? Email(string? value)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return "Enter your e-mail address.";
        }

        var at = text.IndexOf('@', StringComparison.Ordinal);
        var valid = at > 0 && at == text.LastIndexOf('@') && !text.Any(char.IsWhiteSpace)
            && text.IndexOf('.', at) is var dot && dot > at + 1 && dot < text.Length - 1;
        return valid ? null : "Enter a complete e-mail address, for example name@example.com.";
    }

    public static string? NewPassword(string? value) => value switch
    {
        null or "" => "Choose a password.",
        { Length: < MinimumPasswordLength } => $"Use at least {MinimumPasswordLength.ToString(CultureInfo.InvariantCulture)} characters.",
        { Length: > MaximumPasswordLength } => $"Use at most {MaximumPasswordLength.ToString(CultureInfo.InvariantCulture)} characters.",
        _ when !value.Any(char.IsUpper) || !value.Any(char.IsLower) || !value.Any(char.IsDigit) || value.All(c => char.IsLetterOrDigit(c) || char.IsWhiteSpace(c)) =>
            "Use at least one upper case letter, one lower case letter, one number and one symbol.",
        _ => null,
    };

    public static string? Confirmation(string? value, string? password) =>
        string.IsNullOrEmpty(value) ? "Enter the password again."
        : string.Equals(value, password, StringComparison.Ordinal) ? null
        : "The two passwords are not the same.";

    /// <summary>An alpha-3 country code as printed in a passport (ICAO Doc 9303). The services hold Germany's "D" as DEU.</summary>
    public static string? CountryCode(string? value, string empty)
    {
        var text = value?.Trim();
        return string.IsNullOrEmpty(text) ? empty
            : text.Length == 3 && text.All(char.IsAsciiLetter) ? null
            : "Enter the 3 letters printed in the passport, for example JOR.";
    }

    public static string? WholeNumber(string? value, int minimum, string empty) =>
        string.IsNullOrWhiteSpace(value) ? empty
        : int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= minimum ? null
        : $"Enter a whole number, {minimum.ToString(CultureInfo.InvariantCulture)} or more.";

    /// <summary>A date the traveller types. An empty value is accepted; combine with <see cref="Required"/>.</summary>
    public static string? Date(string? value) =>
        string.IsNullOrWhiteSpace(value) || DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            ? null
            : "Enter the date as year-month-day, for example 2027-03-25.";
}
