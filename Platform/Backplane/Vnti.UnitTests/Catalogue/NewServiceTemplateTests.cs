using Vnti.Core.Services.Catalogue;

namespace Vnti.UnitTests.Catalogue;

/// <summary>
/// OP item 31: the guided "New service" form in the government portal (lib/service-template.ts) builds these shapes;
/// the node must accept them as they are.
/// </summary>
public sealed class NewServiceTemplateTests
{
    private const string Paid = """
        {"description":"Trusted traveller pre-clearance","currency":"TTD","fees":[{"code":"service-fee","label":"Service fee","amount":150,"appliesWhen":"always","recipient":"government"}],
         "questions":[],"validityDays":365,"maxStayDays":90,"expediteAvailable":false,"rules":[],
         "workflow":{"steps":[{"id":"review","type":"humanTask","name":"Officer review","role":"officer","next":"end"},{"id":"end","type":"end","name":"End"}]},
         "firstApproval":"accepted","maxEntries":null,"paymentRequired":true}
        """;

    private const string Free = """
        {"description":"Free","currency":"TTD","fees":[],"questions":[],"validityDays":30,"maxStayDays":30,"expediteAvailable":false,"rules":[],
         "workflow":{"steps":[{"id":"review","type":"humanTask","name":"Officer review","role":"officer","next":"end"},{"id":"end","type":"end","name":"End"}]},
         "firstApproval":"none","maxEntries":1,"paymentRequired":false}
        """;

    [Theory]
    [InlineData(Paid)]
    [InlineData(Free)]
    public void Guided_form_definitions_are_valid(string json)
    {
        var definition = ProductDefinition.Parse(json);
        Assert.Empty(definition.Validate());
        Assert.Empty(definition.Workflow.Validate(definition.Questions));
    }
}
