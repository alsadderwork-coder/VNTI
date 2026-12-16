using System.Globalization;
using System.Text.Json;

namespace Vnti.Wallet.Core.Content;

/// <summary>One run of text with its marks. A link carries only an https or mailto address.</summary>
public sealed record RichSpan(string Text, bool Bold = false, bool Italic = false, bool Underline = false, bool Strike = false, string? Link = null);

/// <summary>Kinds of block the app draws natively.</summary>
public enum RichBlockKind
{
    Paragraph,
    Heading,
    ListItem,
    Quote,
    Rule,
}

/// <param name="Level">Heading level 2 to 4; for list items, the nesting depth from 0.</param>
/// <param name="Marker">The bullet or number shown before a list item.</param>
public sealed record RichBlock(RichBlockKind Kind, IReadOnlyList<RichSpan> Spans, int Level = 0, string? Marker = null, string? Align = null);

/// <summary>
/// Turns a destination's rich-text document (ProseMirror JSON, ADR-040) into plain blocks the app draws with native
/// labels. The app never renders HTML: unknown nodes are skipped, unknown marks are dropped and only https and mailto
/// links survive, so a document that passed the node and home checks cannot run script or load anything on the phone.
/// </summary>
public static class RichBlocks
{
    private const int MaxDepth = 12;
    private static readonly HashSet<string> Alignments = new(StringComparer.Ordinal) { "left", "center", "right", "justify" };

    public static IReadOnlyList<RichBlock> From(JsonElement doc)
    {
        var blocks = new List<RichBlock>();
        if (doc.ValueKind == JsonValueKind.Object && TypeOf(doc) == "doc")
        {
            Walk(Children(doc), blocks, 0, false);
        }

        return blocks;
    }

    /// <summary>The value for the reader's language, else the default language, else any.</summary>
    public static T? Pick<T>(IReadOnlyDictionary<string, T>? values, string? language, string? defaultLanguage)
    {
        if (values is null || values.Count == 0)
        {
            return default;
        }

        if (language is not null)
        {
            if (values.TryGetValue(language, out var exact))
            {
                return exact;
            }

            // pt-BR content serves a "pt" reader, and "pt" content serves a pt-BR reader.
            var primary = language.Split('-')[0];
            if (values.FirstOrDefault(v => v.Key == primary || v.Key.StartsWith(primary + "-", StringComparison.Ordinal)) is { Key: not null } near)
            {
                return near.Value;
            }
        }

        return defaultLanguage is not null && values.TryGetValue(defaultLanguage, out var fallback) ? fallback : values.Values.First();
    }

    /// <summary>Right-to-left scripts the content editor offers.</summary>
    public static bool IsRightToLeft(string? language) => language?.Split('-')[0] is "ar" or "he" or "fa" or "ur";

    /// <summary>The reader's language as the content keys it: the device's two-letter code, with region where content uses one.</summary>
    public static string DeviceLanguage(CultureInfo culture) => culture.TwoLetterISOLanguageName.ToLowerInvariant();

    public static bool IsSafeLink(string? href) =>
        Uri.TryCreate(href, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeMailto);

    private static void Walk(IEnumerable<JsonElement> nodes, List<RichBlock> blocks, int depth, bool quoted)
    {
        if (depth > MaxDepth)
        {
            return;
        }

        foreach (var node in nodes)
        {
            switch (TypeOf(node))
            {
                case "paragraph":
                    blocks.Add(new RichBlock(quoted ? RichBlockKind.Quote : RichBlockKind.Paragraph, Inline(node), Align: Align(node)));
                    break;
                case "heading":
                    blocks.Add(new RichBlock(RichBlockKind.Heading, Inline(node), Math.Clamp(IntAttr(node, "level") ?? 2, 2, 4), Align: Align(node)));
                    break;
                case "horizontalRule":
                    blocks.Add(new RichBlock(RichBlockKind.Rule, []));
                    break;
                case "blockquote":
                    Walk(Children(node), blocks, depth + 1, true);
                    break;
                case "bulletList":
                    List(node, blocks, depth, _ => "•");
                    break;
                case "orderedList":
                    var start = IntAttr(node, "start") ?? 1;
                    List(node, blocks, depth, i => (start + i).ToString(CultureInfo.InvariantCulture) + ".");
                    break;
            }
        }
    }

    private static void List(JsonElement list, List<RichBlock> blocks, int depth, Func<int, string> marker)
    {
        var index = 0;
        foreach (var item in Children(list).Where(c => TypeOf(c) == "listItem"))
        {
            var first = true;
            foreach (var child in Children(item))
            {
                if (TypeOf(child) is "paragraph" or "heading")
                {
                    blocks.Add(new RichBlock(RichBlockKind.ListItem, Inline(child), depth, first ? marker(index) : null));
                    first = false;
                }
                else if (depth < MaxDepth)
                {
                    Walk([child], blocks, depth + 1, false);
                }
            }

            index++;
        }
    }

    private static List<RichSpan> Inline(JsonElement node)
    {
        var spans = new List<RichSpan>();
        foreach (var child in Children(node))
        {
            switch (TypeOf(child))
            {
                case "text" when child.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String:
                    spans.Add(Marked(t.GetString() ?? string.Empty, child));
                    break;
                case "hardBreak":
                    spans.Add(new RichSpan("\n"));
                    break;
            }
        }

        return spans;
    }

    private static RichSpan Marked(string text, JsonElement node)
    {
        var span = new RichSpan(text);
        if (!node.TryGetProperty("marks", out var marks) || marks.ValueKind != JsonValueKind.Array)
        {
            return span;
        }

        foreach (var mark in marks.EnumerateArray())
        {
            span = TypeOf(mark) switch
            {
                "bold" => span with { Bold = true },
                "italic" => span with { Italic = true },
                "underline" => span with { Underline = true },
                "strike" => span with { Strike = true },
                "link" when mark.TryGetProperty("attrs", out var a) && a.ValueKind == JsonValueKind.Object
                    && a.TryGetProperty("href", out var h) && h.ValueKind == JsonValueKind.String && IsSafeLink(h.GetString())
                    => span with { Link = h.GetString() },
                _ => span,
            };
        }

        return span;
    }

    private static IEnumerable<JsonElement> Children(JsonElement node) =>
        node.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.Array ? c.EnumerateArray() : [];

    private static string? TypeOf(JsonElement node) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;

    private static int? IntAttr(JsonElement node, string name) =>
        node.TryGetProperty("attrs", out var a) && a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v)
        && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;

    private static string? Align(JsonElement node) =>
        node.TryGetProperty("attrs", out var a) && a.ValueKind == JsonValueKind.Object && a.TryGetProperty("textAlign", out var v)
        && v.ValueKind == JsonValueKind.String && Alignments.Contains(v.GetString()!) ? v.GetString() : null;
}
