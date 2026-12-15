namespace Vnti.Core.Services.Messaging;

/// <summary>Text in English and, optionally, Arabic (ADR-040). Plain text with paragraphs; never HTML.</summary>
public sealed record LocalText(string En, string? Ar = null)
{
    public const int MaxLength = 4000;

    public string For(string? locale) => locale == "ar" && !string.IsNullOrWhiteSpace(Ar) ? Ar : En;

    internal IEnumerable<string> Validate(string field, int max = MaxLength)
    {
        if (string.IsNullOrWhiteSpace(En))
        {
            yield return $"{field}: English text is required";
        }

        if (En?.Length > max || Ar?.Length > max)
        {
            yield return $"{field}: at most {max} characters per language";
        }
    }
}

public sealed record FaqItem(LocalText Question, LocalText Answer);

/// <summary>What a destination tells travellers about a service (ADR-040 decision 1). Published with the version.</summary>
public sealed record ServiceContent(
    LocalText? Summary = null,
    LocalText? Eligibility = null,
    LocalText? HowToApply = null,
    LocalText? Processing = null,
    IReadOnlyList<FaqItem>? Faq = null)
{
    public const int MaxFaq = 20;

    public IEnumerable<string> Validate()
    {
        foreach (var (field, text) in new[] { ("content.summary", Summary), ("content.eligibility", Eligibility), ("content.howToApply", HowToApply), ("content.processing", Processing) })
        {
            if (text is null)
            {
                continue;
            }

            foreach (var problem in text.Validate(field))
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
            foreach (var problem in (item.Question?.Validate($"content.faq[{index}].question", 300) ?? ["content.faq: question required"]).Concat(item.Answer?.Validate($"content.faq[{index}].answer") ?? ["content.faq: answer required"]))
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

    public IEnumerable<string> Validate()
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
            foreach (var problem in Label.Validate($"attachment '{Code}' label", 120))
            {
                yield return problem;
            }
        }

        if (Hint is not null)
        {
            foreach (var problem in Hint.Validate($"attachment '{Code}' hint", 500))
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
