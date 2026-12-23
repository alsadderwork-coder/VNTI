using Vnti.Core.Services.Applications;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;

namespace Vnti.UnitTests.Applications;

/// <summary>Ahmad 23 December 2026: an officer asks for documents from the country's lookup, plus additional document 1 to 5.</summary>
public sealed class InformationDocumentsTests
{
    private static readonly IReadOnlyList<LookupOption> Choices = InformationDocuments.Choices([new("bank-statement", LocalText.Of(("en", "Bank statement"), ("ar", "كشف حساب بنكي")))]);

    [Fact]
    public void The_additional_documents_follow_the_lookup_and_are_there_without_one()
    {
        Assert.Equal(["bank-statement", "additional-1", "additional-2", "additional-3", "additional-4", "additional-5"], Choices.Select(c => c.Code));
        Assert.Equal(5, InformationDocuments.Choices(null).Count);
    }

    [Fact]
    public void A_code_gets_its_label_and_keeps_whether_it_is_required()
    {
        var resolved = InformationDocuments.Resolve([new("typed by hand", true, "bank-statement"), new("", false, "additional-2")], Choices, "en", out var problem);
        Assert.Null(problem);
        Assert.Equal([("Bank statement", true), ("Additional document 2", false)], resolved!.Select(d => (d.Name, d.Required)));
    }

    [Fact]
    public void Free_text_an_unknown_code_and_a_repeated_code_are_refused()
    {
        Assert.Null(InformationDocuments.Resolve([new("Bank letter")], Choices, "en", out var text));
        Assert.Contains("Bank letter", text, StringComparison.Ordinal);
        Assert.Null(InformationDocuments.Resolve([new("", true, "payslip")], Choices, "en", out var unknown));
        Assert.Contains("payslip", unknown, StringComparison.Ordinal);
        Assert.Null(InformationDocuments.Resolve([new("", true, "additional-1"), new("", true, "additional-1")], Choices, "en", out var twice));
        Assert.Contains("once", twice, StringComparison.Ordinal);
    }
}
