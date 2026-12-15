using System.Text.Json;
using Vnti.Wallet.Core.Content;

namespace Vnti.UnitTests.Wallet;

/// <summary>The app draws service content natively from the rich-text JSON (ADR-040); nothing unsafe survives.</summary>
public sealed class RichBlocksTests
{
    [Fact]
    public void Headings_lists_marks_and_safe_links_become_blocks()
    {
        var doc = JsonDocument.Parse("""
            {"type":"doc","content":[
              {"type":"heading","attrs":{"level":3},"content":[{"type":"text","text":"Who can apply"}]},
              {"type":"paragraph","attrs":{"textAlign":"center"},"content":[
                {"type":"text","text":"Read "},
                {"type":"text","text":"this","marks":[{"type":"bold"},{"type":"link","attrs":{"href":"https://gov.example/visa"}}]},
                {"type":"hardBreak"},
                {"type":"text","text":"bad","marks":[{"type":"link","attrs":{"href":"javascript:alert(1)"}},{"type":"script"}]}]},
              {"type":"orderedList","attrs":{"start":3},"content":[
                {"type":"listItem","content":[{"type":"paragraph","content":[{"type":"text","text":"one"}]},
                  {"type":"bulletList","content":[{"type":"listItem","content":[{"type":"paragraph","content":[{"type":"text","text":"nested"}]}]}]}]},
                {"type":"listItem","content":[{"type":"paragraph","content":[{"type":"text","text":"two"}]}]}]},
              {"type":"blockquote","content":[{"type":"paragraph","content":[{"type":"text","text":"quoted"}]}]},
              {"type":"horizontalRule"},
              {"type":"iframe","attrs":{"src":"https://evil.example"}}
            ]}
            """).RootElement;

        var blocks = RichBlocks.From(doc);

        Assert.Equal(RichBlockKind.Heading, blocks[0].Kind);
        Assert.Equal(3, blocks[0].Level);
        Assert.Equal("center", blocks[1].Align);
        Assert.Equal("https://gov.example/visa", blocks[1].Spans[1].Link);
        Assert.True(blocks[1].Spans[1].Bold);
        Assert.Equal("\n", blocks[1].Spans[2].Text);
        Assert.Null(blocks[1].Spans[3].Link);
        Assert.Equal(("3.", 0), (blocks[2].Marker, blocks[2].Level));
        Assert.Equal(("•", 1, "nested"), (blocks[3].Marker, blocks[3].Level, blocks[3].Spans[0].Text));
        Assert.Equal("4.", blocks[4].Marker);
        Assert.Equal(RichBlockKind.Quote, blocks[5].Kind);
        Assert.Equal(RichBlockKind.Rule, blocks[6].Kind);
        Assert.Equal(7, blocks.Count);
    }

    [Fact]
    public void Not_a_document_gives_nothing() =>
        Assert.Empty(RichBlocks.From(JsonDocument.Parse("""{"type":"paragraph"}""").RootElement));

    [Theory]
    [InlineData("fr", "fr")]
    [InlineData("pt", "pt-BR")]
    [InlineData("de", "en")]
    [InlineData(null, "en")]
    public void Language_falls_back_to_near_then_default(string? reader, string expected)
    {
        var values = new Dictionary<string, string> { ["en"] = "en", ["fr"] = "fr", ["pt-BR"] = "pt-BR", ["ar"] = "ar" };
        Assert.Equal(expected, RichBlocks.Pick(values, reader, "en"));
    }

    [Fact]
    public void Right_to_left_languages() => Assert.True(RichBlocks.IsRightToLeft("ar") && RichBlocks.IsRightToLeft("fa-IR") && !RichBlocks.IsRightToLeft("fr"));
}
