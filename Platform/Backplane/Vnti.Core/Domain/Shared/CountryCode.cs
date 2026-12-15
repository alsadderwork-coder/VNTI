namespace Vnti.Core.Domain.Shared;

/// <summary>ISO 3166-1 alpha-2 country code in upper case, for example "SA".</summary>
public readonly record struct CountryCode
{
    public string Value { get; }

    private CountryCode(string value) => Value = value;

    public static CountryCode Parse(string value)
    {
        if (!TryParse(value, out var code))
        {
            throw new ArgumentException("A country code is two ASCII letters (ISO 3166-1 alpha-2).", nameof(value));
        }

        return code;
    }

    public static bool TryParse(string? value, out CountryCode code)
    {
        code = default;
        if (value is not { Length: 2 } || !char.IsAsciiLetter(value[0]) || !char.IsAsciiLetter(value[1]))
        {
            return false;
        }

        code = new CountryCode(value.ToUpperInvariant());
        return true;
    }

    public override string ToString() => Value;
}
