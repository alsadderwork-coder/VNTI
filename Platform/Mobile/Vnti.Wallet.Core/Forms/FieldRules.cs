using System.Globalization;
using Vnti.Wallet.Core.Texts;

namespace Vnti.Wallet.Core.Forms;

/// <summary>
/// What the app checks in a form before it calls a service (ADR-078). Each rule returns the sentence shown under the
/// field in the reader's language, or null when the value is acceptable. The services check everything again; these rules
/// only save the traveller a refused request.
/// </summary>
public sealed class FieldRules(TextCatalogue texts)
{
    /// <summary>The home service's rule for travellers (PasswordHasher.CheckPolicy, ADR-079); the minimum goes back to 15 before deployment.</summary>
    public const int MinimumPasswordLength = 8;
    public const int MaximumPasswordLength = 128;

    public static string? Required(string? value, string message) => string.IsNullOrWhiteSpace(value) ? message : null;

    /// <summary>A required field, named by its label.</summary>
    public string? Filled(string? value) => Required(value, texts.T("app.rule.required"));

    public string? Email(string? value)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return texts.T("app.rule.email");
        }

        var at = text.IndexOf('@', StringComparison.Ordinal);
        var valid = at > 0 && at == text.LastIndexOf('@') && !text.Any(char.IsWhiteSpace)
            && text.IndexOf('.', at) is var dot && dot > at + 1 && dot < text.Length - 1;
        return valid ? null : texts.T("app.rule.emailShape");
    }

    /// <summary>ADR-096: the whole name as in the passport, the rule of the home service: letters, and no digits.</summary>
    public string? PassportName(string? value) =>
        string.IsNullOrWhiteSpace(value) ? texts.T("app.rule.required")
        : !value.Any(char.IsLetter) || value.Any(c => char.IsDigit(c) || char.IsControl(c)) ? texts.T("register.nameLetters")
        : null;

    public string? NewPassword(string? value) => value switch
    {
        null or "" => texts.T("app.rule.password"),
        { Length: < MinimumPasswordLength } => texts.T("app.rule.passwordShort", ("count", MinimumPasswordLength)),
        { Length: > MaximumPasswordLength } => texts.T("app.rule.passwordLong", ("count", MaximumPasswordLength)),
        _ when !value.Any(char.IsUpper) || !value.Any(char.IsLower) || !value.Any(char.IsDigit) || value.All(c => char.IsLetterOrDigit(c) || char.IsWhiteSpace(c)) =>
            texts.T("password.kinds"),
        _ => null,
    };

    public string? Confirmation(string? value, string? password) =>
        string.IsNullOrEmpty(value) ? texts.T("app.rule.passwordAgain")
        : string.Equals(value, password, StringComparison.Ordinal) ? null
        : texts.T("reset.mismatch");

    public string? WholeNumber(string? value, int minimum, int maximum) =>
        string.IsNullOrWhiteSpace(value) ? texts.T("app.rule.required")
        : int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= minimum && number <= maximum ? null
        : texts.T("app.rule.wholeNumber", ("from", minimum), ("to", maximum));

    /// <summary>A number with or without decimals; an empty field is not checked here.</summary>
    public string? Number(string? value) =>
        string.IsNullOrWhiteSpace(value) || decimal.TryParse(value.Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _) ? null : texts.T("app.rule.number");

    /// <summary>ADR-061: the number of a residence permit, as the home service takes it.</summary>
    public string? PermitNumber(string? value) => value?.Trim() switch
    {
        null or "" => texts.T("app.rule.required"),
        { Length: < 4 or > 30 } => texts.T("app.rule.length", ("from", 4), ("to", 30)),
        _ => null,
    };

    /// <summary>A passport number as the home service keeps it: a space or hyphen typed in it is not part of it.</summary>
    public static string DocumentNumber(string? value) => string.Concat((value ?? string.Empty).ToUpperInvariant().Where(char.IsLetterOrDigit));
}
