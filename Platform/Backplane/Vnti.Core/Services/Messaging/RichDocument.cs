using System.Text.Json;

namespace Vnti.Core.Services.Messaging;

/// <summary>
/// Formatted service content (ADR-040 amendment). Stored as a document tree in the editor's JSON form (ProseMirror),
/// never as HTML: the portals build the markup themselves from a closed set of node and mark types, so no script,
/// style or event attribute can reach a traveller's browser. A node checks every document before publication and a
/// home service checks it again before mirroring another country's publication.
/// </summary>
public static class RichDocument
{
    public const int MaxNodes = 2000;
    public const int MaxDepth = 12;
    public const int MaxTextLength = 20000;
    public const int MaxHrefLength = 500;

    /// <summary>Block and inline node types, with the attributes each may carry.</summary>
    private static readonly Dictionary<string, string[]> Nodes = new(StringComparer.Ordinal)
    {
        ["doc"] = [],
        ["paragraph"] = ["textAlign"],
        ["heading"] = ["level", "textAlign"],
        ["bulletList"] = [],
        ["orderedList"] = ["start", "type"],
        ["listItem"] = [],
        ["blockquote"] = [],
        ["horizontalRule"] = [],
        ["hardBreak"] = [],
        ["text"] = [],
    };

    private static readonly Dictionary<string, string[]> Marks = new(StringComparer.Ordinal)
    {
        ["bold"] = [],
        ["italic"] = [],
        ["underline"] = [],
        ["strike"] = [],
        ["link"] = ["href", "target", "rel", "class"],
    };

    /// <summary>Links may point only to web pages and mail addresses.</summary>
    public static bool IsAllowedHref(string? href) =>
        href is { Length: > 0 and <= MaxHrefLength }
        && (href.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
        && !href.Any(char.IsControl)
        && Uri.TryCreate(href, UriKind.Absolute, out _);

    public static IReadOnlyList<string> Validate(JsonElement doc, string field)
    {
        var problems = new List<string>();
        if (doc.ValueKind != JsonValueKind.Object || Type(doc) != "doc")
        {
            problems.Add($"{field}: must be a rich-text document");
            return problems;
        }

        var nodes = 0;
        var text = 0;
        Walk(doc, 0);
        if (nodes > MaxNodes)
        {
            problems.Add($"{field}: at most {MaxNodes} elements");
        }

        if (text > MaxTextLength)
        {
            problems.Add($"{field}: at most {MaxTextLength} characters");
        }

        return problems;

        void Walk(JsonElement node, int depth)
        {
            if (problems.Count > 0)
            {
                return;
            }

            nodes++;
            if (depth > MaxDepth || nodes > MaxNodes)
            {
                problems.Add($"{field}: nested too deeply or too long");
                return;
            }

            var type = Type(node);
            if (type is null || !Nodes.TryGetValue(type, out var allowed))
            {
                problems.Add($"{field}: element '{type}' is not allowed");
                return;
            }

            foreach (var property in node.EnumerateObject())
            {
                switch (property.Name)
                {
                    case "type":
                        break;
                    case "attrs":
                        CheckAttrs(property.Value, allowed, type);
                        break;
                    case "content" when property.Value.ValueKind == JsonValueKind.Array && type != "text":
                        foreach (var child in property.Value.EnumerateArray())
                        {
                            Walk(child, depth + 1);
                        }

                        break;
                    case "text" when type == "text" && property.Value.ValueKind == JsonValueKind.String:
                        text += property.Value.GetString()!.Length;
                        break;
                    case "marks" when type == "text" && property.Value.ValueKind == JsonValueKind.Array:
                        foreach (var mark in property.Value.EnumerateArray())
                        {
                            var markType = Type(mark);
                            if (markType is null || !Marks.TryGetValue(markType, out var markAttrs))
                            {
                                problems.Add($"{field}: formatting '{markType}' is not allowed");
                                return;
                            }

                            if (mark.TryGetProperty("attrs", out var attrs))
                            {
                                CheckAttrs(attrs, markAttrs, markType);
                            }

                            if (markType == "link" && !IsAllowedHref(attrs.ValueKind == JsonValueKind.Object && attrs.TryGetProperty("href", out var href) && href.ValueKind == JsonValueKind.String ? href.GetString() : null))
                            {
                                problems.Add($"{field}: links must start with https:// or mailto:");
                                return;
                            }
                        }

                        break;
                    default:
                        problems.Add($"{field}: property '{property.Name}' is not allowed on '{type}'");
                        return;
                }
            }

            if (type == "heading" && node.TryGetProperty("attrs", out var a) && a.ValueKind == JsonValueKind.Object
                && a.TryGetProperty("level", out var level) && (!level.TryGetInt32Safe(out var l) || l is < 2 or > 4))
            {
                problems.Add($"{field}: headings must be level 2 to 4");
            }
        }

        void CheckAttrs(JsonElement attrs, string[] allowed, string type)
        {
            if (attrs.ValueKind == JsonValueKind.Null)
            {
                return;
            }

            if (attrs.ValueKind != JsonValueKind.Object)
            {
                problems.Add($"{field}: attributes of '{type}' must be an object");
                return;
            }

            foreach (var attr in attrs.EnumerateObject())
            {
                if (!allowed.Contains(attr.Name) || attr.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                {
                    problems.Add($"{field}: attribute '{attr.Name}' is not allowed on '{type}'");
                    return;
                }
            }
        }
    }

    /// <summary>True when the document holds no text.</summary>
    public static bool IsBlank(JsonElement doc) => PlainText(doc).Trim().Length == 0;

    /// <summary>The document's text, blocks separated by line breaks (for search, notifications and the mobile app).</summary>
    public static string PlainText(JsonElement doc)
    {
        var builder = new System.Text.StringBuilder();
        Append(doc);
        return builder.ToString();

        void Append(JsonElement node)
        {
            if (node.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            if (node.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String)
            {
                builder.Append(t.GetString());
            }

            if (node.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
            {
                foreach (var child in content.EnumerateArray())
                {
                    Append(child);
                }
            }

            if (Type(node) is "paragraph" or "heading" or "listItem" or "hardBreak")
            {
                builder.Append('\n');
            }
        }
    }

    /// <summary>A document of plain paragraphs, one per non-empty line block.</summary>
    public static JsonElement FromPlainText(string text)
    {
        var paragraphs = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => new { type = "paragraph", content = new object[] { new { type = "text", text = p } } });
        return JsonSerializer.SerializeToElement(new { type = "doc", content = paragraphs });
    }

    private static bool TryGetInt32Safe(this JsonElement value, out int result)
    {
        result = 0;
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out result);
    }

    private static string? Type(JsonElement node) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
}
