using System.Text.RegularExpressions;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Messaging;

namespace Vnti.Core.Services.Notifications;

/// <summary>
/// What a destination may configure in traveller notifications (FR-NOT-002) and how a template is
/// filled in. Only the placeholders below exist, so a template cannot pull decision reasons,
/// screening details or other case content into an e-mail (FR-NOT-003).
/// </summary>
public static partial class NotificationTemplateRules
{
    /// <summary>Used for a status that has no template of its own.</summary>
    public const string DefaultEvent = "default";

    /// <summary>ADR-094: the authorisation is valid again after a suspension; not a status of its own.</summary>
    public const string Reinstated = "Reinstated";

    /// <summary>
    /// ADR-094: events the default template never answers for: the home service has its own text for each of them, which says
    /// more than "your application is now ...". A country can still write a template for exactly this event.
    /// </summary>
    public static readonly IReadOnlySet<string> OwnText = new HashSet<string>(StringComparer.Ordinal) { nameof(DraftStatus.Suspended), nameof(DraftStatus.Revoked), Reinstated };

    public const string Email = "email";

    public const int MaxSubjectLength = 200;
    public const int MaxBodyLength = 4000;

    /// <summary>Channels a template can target. SMS waits for a verified phone number in the profile (hand-over A16).</summary>
    public static readonly IReadOnlyList<string> Channels = [Email];

    /// <summary>
    /// Languages offered first in the editor. Any ISO 639 tag is accepted (ADR-042), so a destination can write
    /// templates in its own languages, for example Haitian Creole or Dutch.
    /// </summary>
    public static readonly IReadOnlyList<string> Languages = ["en", "ar", "es", "fr", "ht", "nl", "pt"];

    public static readonly IReadOnlyList<string> Placeholders = ["applicationNumber", "destination", "status", "nextAction"];

    /// <summary>The default plus every status the traveller can be told about.</summary>
    public static readonly IReadOnlyList<string> Events =
        [DefaultEvent, .. Enum.GetNames<DraftStatus>().Where(s => s is not (nameof(DraftStatus.Draft) or nameof(DraftStatus.Submitting))), Reinstated];

    public static void Validate(string eventKey, string language, string channel, string subject, string body)
    {
        if (!Events.Contains(eventKey))
        {
            throw ServiceProblemException.Invalid("event", $"unknown event; use one of {string.Join(", ", Events)}");
        }

        if (!ContentLanguages.IsValidTag(language))
        {
            throw ServiceProblemException.Invalid("language", "use an ISO 639 language code, for example en, ar, fr or pt-BR");
        }

        if (!Channels.Contains(channel))
        {
            throw ServiceProblemException.Invalid("channel", $"use one of {string.Join(", ", Channels)}");
        }

        if (string.IsNullOrWhiteSpace(subject) || subject.Length > MaxSubjectLength || subject.Contains('\n', StringComparison.Ordinal))
        {
            throw ServiceProblemException.Invalid("subject", $"a subject of one line and at most {MaxSubjectLength} characters is required");
        }

        if (string.IsNullOrWhiteSpace(body) || body.Length > MaxBodyLength)
        {
            throw ServiceProblemException.Invalid("body", $"a body of at most {MaxBodyLength} characters is required");
        }

        var unknown = PlaceholderPattern().Matches(subject + body)
            .Select(m => m.Groups[1].Value)
            .Where(name => !Placeholders.Contains(name))
            .Distinct()
            .ToList();
        if (unknown.Count > 0)
        {
            throw ServiceProblemException.Invalid("placeholder", $"unknown placeholders {string.Join(", ", unknown)}; use {string.Join(", ", Placeholders)}");
        }
    }

    /// <summary>Replaces {name} with its value; a missing value becomes empty, and whitespace left at the edges is trimmed.</summary>
    public static string Render(string text, IReadOnlyDictionary<string, string?> values) =>
        PlaceholderPattern().Replace(text, m => values.TryGetValue(m.Groups[1].Value, out var value) ? value ?? string.Empty : string.Empty).Trim();

    [GeneratedRegex(@"\{([A-Za-z]+)\}")]
    private static partial Regex PlaceholderPattern();
}
