using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;

namespace Vnti.UnitTests.Catalogue;

/// <summary>
/// OP item 31: the guided "New service" form in the government portal (lib/service-template.ts) builds these shapes;
/// the node must accept them as they are.
/// </summary>
public sealed class NewServiceTemplateTests
{
    private const string Multiple = """
        {"description":"Trusted traveller pre-clearance","currency":"TTD","fees":[],
         "questions":[],"validityDays":365,"maxStayDays":90,"expediteAvailable":false,"rules":[],
         "workflow":{"steps":[{"id":"review","type":"humanTask","name":"Officer review","role":"officer","next":"end"},{"id":"end","type":"end","name":"End"}]},
         "firstApproval":"accepted","maxEntries":null,"paymentRequired":false}
        """;

    private const string Free = """
        {"description":"Free","currency":"TTD","fees":[],"questions":[],"validityDays":30,"maxStayDays":30,"expediteAvailable":false,"rules":[],
         "workflow":{"steps":[{"id":"review","type":"humanTask","name":"Officer review","role":"officer","next":"end"},{"id":"end","type":"end","name":"End"}]},
         "firstApproval":"none","maxEntries":1,"paymentRequired":false}
        """;

    [Theory]
    [InlineData(Multiple)]
    [InlineData(Free)]
    public void Guided_form_definitions_are_valid(string json)
    {
        var definition = ProductDefinition.Parse(json);
        Assert.Empty(definition.Validate());
        Assert.Empty(definition.Workflow.Validate(definition.Questions));
    }

    /// <summary>ADR-074 as amended (Ahmad, 22 December 2026): a destination service may not charge at application.</summary>
    [Fact]
    public void A_destination_service_with_an_application_fee_is_refused()
    {
        var free = ProductDefinition.Parse(Multiple);
        var fee = new FeeLineDefinition("service-fee", "Service fee", 150, FeeConditions.Always, "government");
        Assert.Contains((free with { Fees = [fee] }).Validate(), p => p.StartsWith("a destination service charges nothing", StringComparison.Ordinal));
        Assert.Contains((free with { PaymentRequired = true }).Validate(), p => p.StartsWith("a destination service charges nothing", StringComparison.Ordinal));
        Assert.Contains((free with { FeeDue = FeeDueStages.Workflow }).Validate(), p => p.StartsWith("a destination service charges nothing", StringComparison.Ordinal));
    }
}
