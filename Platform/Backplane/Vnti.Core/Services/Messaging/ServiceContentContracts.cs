namespace Vnti.Core.Services.Messaging;

/// <summary>
/// Content languages (ADR-040 amendment): any number of languages, keyed by a lowercase ISO 639 code with an optional
/// region ("en", "ar", "fr", "pt-BR"). One of them is the product's default language, which must always be filled.
/// </summary>
public static class ContentLanguages
{
    public const string Default = "en";
    public const int MaxLanguages = 12;

    public static bool IsValidTag(string? tag) =>
        tag is { Length: >= 2 and <= 8 }
        && tag.Split('-') is var parts && parts.Length <= 2
        && parts[0].Length is 2 or 3 && parts[0].All(char.IsAsciiLetterLower)
        && (parts.Length == 1 || (parts[1].Length == 2 && parts[1].All(char.IsAsciiLetterUpper)));

    /// <summary>The value in <paramref name="language"/>, else in the default language, else any.</summary>
    public static T? Pick<T>(IReadOnlyDictionary<string, T>? values, string? language, string defaultLanguage)
    {
        if (values is null || values.Count == 0)
        {
            return default;
        }

        return language is not null && values.TryGetValue(language, out var v) ? v
            : values.TryGetValue(defaultLanguage, out var d) ? d
            : values.Values.First();
    }

    internal static IEnumerable<string> CheckKeys(IEnumerable<string> keys, string field, string defaultLanguage, bool requireDefault)
    {
        var list = keys.ToList();
        if (list.FirstOrDefault(k => !IsValidTag(k)) is { } bad)
        {
            yield return $"{field}: '{bad}' is not a language code (use ISO 639, for example en, ar, fr, pt-BR)";
        }

        if (list.Count > MaxLanguages)
        {
            yield return $"{field}: at most {MaxLanguages} languages";
        }

        if (requireDefault && !list.Contains(defaultLanguage))
        {
            yield return $"{field}: text in the default language '{defaultLanguage}' is required";
        }
    }
}

/// <summary>Plain text per language (labels, questions, hints). Never HTML.</summary>
public sealed class LocalText : Dictionary<string, string>
{
    public const int MaxLength = 4000;

    public LocalText() : base(StringComparer.Ordinal)
    {
    }

    public LocalText(string language, string text) : this() => this[language] = text;

    public static LocalText Of(params (string Language, string Text)[] values)
    {
        var result = new LocalText();
        foreach (var (language, text) in values)
        {
            result[language] = text;
        }

        return result;
    }

    public string For(string? language, string defaultLanguage = ContentLanguages.Default) => ContentLanguages.Pick(this, language, defaultLanguage) ?? string.Empty;

    internal IEnumerable<string> Validate(string field, string defaultLanguage, int max = MaxLength)
    {
        foreach (var problem in ContentLanguages.CheckKeys(Keys, field, defaultLanguage, requireDefault: true))
        {
            yield return problem;
        }

        if (TryGetValue(defaultLanguage, out var main) && string.IsNullOrWhiteSpace(main))
        {
            yield return $"{field}: text in the default language '{defaultLanguage}' is required";
        }

        if (Values.Any(v => v?.Length > max))
        {
            yield return $"{field}: at most {max} characters per language";
        }
    }
}

/// <summary>Formatted text per language, as rich-text documents (see <see cref="RichDocument"/>).</summary>
public sealed class RichText : Dictionary<string, System.Text.Json.JsonElement>
{
    public RichText() : base(StringComparer.Ordinal)
    {
    }

    internal IEnumerable<string> Validate(string field, string defaultLanguage)
    {
        foreach (var problem in ContentLanguages.CheckKeys(Keys, field, defaultLanguage, requireDefault: true))
        {
            yield return problem;
        }

        foreach (var (language, doc) in this)
        {
            foreach (var problem in RichDocument.Validate(doc, $"{field}.{language}"))
            {
                yield return problem;
            }
        }

        if (TryGetValue(defaultLanguage, out var main) && RichDocument.IsBlank(main))
        {
            yield return $"{field}: text in the default language '{defaultLanguage}' is required";
        }
    }
}

public sealed record FaqItem(LocalText Question, RichText Answer);

/// <summary>What a destination tells travellers about a service (ADR-040 decision 1). Published with the version.</summary>
public sealed record ServiceContent(
    LocalText? Summary = null,
    RichText? Eligibility = null,
    RichText? HowToApply = null,
    RichText? Processing = null,
    IReadOnlyList<FaqItem>? Faq = null)
{
    public const int MaxFaq = 20;

    public IEnumerable<string> Validate(string defaultLanguage)
    {
        if (Summary is not null)
        {
            foreach (var problem in Summary.Validate("content.summary", defaultLanguage, 600))
            {
                yield return problem;
            }
        }

        foreach (var (field, text) in new[] { ("content.eligibility", Eligibility), ("content.howToApply", HowToApply), ("content.processing", Processing) })
        {
            foreach (var problem in text?.Validate(field, defaultLanguage) ?? [])
            {
                yield return problem;
            }
        }

        if (Faq is { Count: > MaxFaq })
        {
            yield return $"content.faq: at most {MaxFaq} questions";
        }

        foreach (var (item, index) in (Faq ?? []).Select((f, i) => (f, i)))
        {
            foreach (var problem in (item.Question?.Validate($"content.faq[{index}].question", defaultLanguage, 300) ?? ["content.faq: question required"])
                .Concat(item.Answer?.Validate($"content.faq[{index}].answer", defaultLanguage) ?? ["content.faq: answer required"]))
            {
                yield return problem;
            }
        }
    }
}

/// <summary>A document the traveller attaches to an application (ADR-040 decision 3).</summary>
public sealed record AttachmentRequirement(
    string Code,
    LocalText Label,
    LocalText? Hint = null,
    bool Required = true,
    IReadOnlyList<string>? MediaTypes = null,
    int MaxSizeKb = 2048)
{
    public const int MaxCount = 8;
    public const int MaxSizeLimitKb = 5120;
    public const int MinSizeLimitKb = 50;

    /// <summary>Formats a destination may accept; checked by content, not by name.</summary>
    public static readonly IReadOnlyList<string> SupportedMediaTypes = ["application/pdf", "image/jpeg", "image/png"];

    public IReadOnlyList<string> AcceptedMediaTypes => MediaTypes is { Count: > 0 } ? MediaTypes : SupportedMediaTypes;

    public IEnumerable<string> Validate(string defaultLanguage = ContentLanguages.Default)
    {
        if (string.IsNullOrWhiteSpace(Code) || Code.Length > 40 || !char.IsAsciiLetterLower(Code[0]) || !Code.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-'))
        {
            yield return $"attachment '{Code}': code must be 1 to 40 lowercase letters, digits or '-', starting with a letter";
        }

        if (Label is null)
        {
            yield return $"attachment '{Code}': label required";
        }
        else
        {
            foreach (var problem in Label.Validate($"attachment '{Code}' label", defaultLanguage, 120))
            {
                yield return problem;
            }
        }

        if (Hint is not null)
        {
            foreach (var problem in Hint.Validate($"attachment '{Code}' hint", defaultLanguage, 500))
            {
                yield return problem;
            }
        }

        if (MediaTypes?.FirstOrDefault(m => !SupportedMediaTypes.Contains(m)) is { } unsupported)
        {
            yield return $"attachment '{Code}': format '{unsupported}' is not supported ({string.Join(", ", SupportedMediaTypes)})";
        }

        if (MaxSizeKb is < MinSizeLimitKb or > MaxSizeLimitKb)
        {
            yield return $"attachment '{Code}': maxSizeKb must be between {MinSizeLimitKb} and {MaxSizeLimitKb}";
        }
    }
}

/// <summary>The operator's platform fee in force when the version was published (ADR-040 decision 2). Indicative only.</summary>
public sealed record PlatformFeeSnapshot(string Label, decimal Amount, decimal? ExpeditedAmount, string ScheduleVersion);

/// <summary>A document the traveller attached, as sent to the one destination it was uploaded for (ADR-040).</summary>
/// <param name="ContentBase64">The file; the node keeps it apart from the package, encrypted, and removes it from the stored package.</param>
public sealed record AttachmentV1(string Code, string FileName, string MediaType, int SizeBytes, string Sha256, string? ContentBase64);
