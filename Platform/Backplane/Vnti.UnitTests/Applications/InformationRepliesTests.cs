using Vnti.Core.Services.Applications;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;

namespace Vnti.UnitTests.Applications;

/// <summary>O37: an answer to an information request carries the documents and form answers the request names.</summary>
public sealed class InformationRepliesTests
{
    private static readonly InformationForm Form = new(
        "EMPLOYER", new LocalText { ["en"] = "Employer" },
        new FormLayout([new FormRow("r1", 2, [
            new FormColumn("c1", [new FormControl("employer", FormControlKinds.Textbox, new LocalText { ["en"] = "Employer" }, Required: true)]),
            new FormColumn("c2", [new FormControl("sector", FormControlKinds.ComboList, new LocalText { ["en"] = "Sector" }, Lookup: "sectors")]),
        ])]),
        "en",
        new Dictionary<string, IReadOnlyList<LookupOption>> { ["sectors"] = [new LookupOption("it", new LocalText { ["en"] = "IT" })] });

    private static InformationRequestView Request(IReadOnlyList<RequestedDocument>? documents = null, InformationForm? form = null) =>
        new(Guid.NewGuid(), "Question", DateTimeOffset.UnixEpoch, documents, form);

    [Fact]
    public void A_plain_question_needs_text()
    {
        Assert.NotEmpty(InformationReplies.Problems(Request(), " ", new Dictionary<string, string>(), []));
        Assert.Empty(InformationReplies.Problems(Request(), "Yes", new Dictionary<string, string>(), []));
    }

    [Fact]
    public void Required_documents_need_a_file_and_unknown_files_are_refused()
    {
        var request = Request([new RequestedDocument("Letter"), new RequestedDocument("Payslip", Required: false)]);
        Assert.Contains("upload Letter", InformationReplies.Problems(request, null, new Dictionary<string, string>(), []));
        Assert.Empty(InformationReplies.Problems(request, null, new Dictionary<string, string>(), ["rfi-1"]));
        Assert.NotEmpty(InformationReplies.Problems(request, null, new Dictionary<string, string>(), ["rfi-1", "rfi-3"]));
    }

    [Fact]
    public void Form_answers_are_checked_and_unknown_fields_dropped()
    {
        var request = Request(form: Form);
        var answers = InformationReplies.FormAnswers(Form, new Dictionary<string, string> { ["employer"] = " Acme ", ["sector"] = "it", ["other"] = "x" });
        Assert.Equal(["employer", "sector"], answers.Keys.Order());
        Assert.Equal("Acme", answers["employer"]);
        Assert.Empty(InformationReplies.Problems(request, null, answers, []));
        Assert.Contains("answer Employer", InformationReplies.Problems(request, null, new Dictionary<string, string>(), []));
        Assert.NotEmpty(InformationReplies.Problems(request, null, new Dictionary<string, string> { ["employer"] = "Acme", ["sector"] = "farming" }, []));
    }
}
