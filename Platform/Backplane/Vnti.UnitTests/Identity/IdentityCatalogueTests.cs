using Vnti.Core.Services.Identity;

namespace Vnti.UnitTests.Identity;

public sealed class IdentityCatalogueTests
{
    [Theory]
    [InlineData("Arab", "عُمَر", true)]
    [InlineData("Arab", "عبد الله", true)]
    [InlineData("Arab", "Omar", false)]
    [InlineData("Latn", "Zoë O'Brien-Núñez", true)]
    [InlineData("Latn", "Омар", false)]
    [InlineData("Cyrl", "Омар", true)]
    [InlineData("Latn", "Omar2", false)]
    [InlineData("Xxxx", "Omar", false)]
    [InlineData("Latn", " ", false)]
    public void Names_must_be_written_in_their_script(string script, string text, bool fits) =>
        Assert.Equal(fits, NameScripts.Fits(script, text));

    [Fact]
    public void Configured_document_types_are_supporting_documents_and_cannot_replace_built_ins()
    {
        var catalogue = new DocumentTypeCatalogue([new("dl", "Driving licence", TravelDocument: true)]);
        var licence = catalogue.Find("DL");
        Assert.NotNull(licence);
        Assert.False(licence.TravelDocument);
        Assert.True(catalogue.Find("p")!.TravelDocument);
        Assert.Throws<InvalidOperationException>(() => new DocumentTypeCatalogue([new("P", "Other passport", true)]));
        Assert.Throws<InvalidOperationException>(() => new DocumentTypeCatalogue([new("TOO-LONG", "x", false)]));
    }
}
