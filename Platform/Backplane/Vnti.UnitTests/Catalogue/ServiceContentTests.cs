using System.Security.Cryptography;
using System.Text.Json;
using Vnti.Api.Common.Federation;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Movement;
using Vnti.Core.Services.Payments;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.UnitTests.Catalogue;

/// <summary>ADR-040: service content, attachment requirements, entry limits and the fee breakdown.</summary>
public sealed class ServiceContentTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Pdf = [.. "%PDF-1.7 synthetic"u8];

    private static ProductDefinition Seed(string country = "JM")
    {
        using var file = JsonDocument.Parse(File.ReadAllText(TestSeeds.Pack(country)));
        return ProductDefinition.Parse(file.RootElement.GetProperty("definition").GetRawText());
    }

    private static AttachmentRequirement Ticket(bool required = true) =>
        new("return-ticket", LocalText.Of(("en", "Return ticket"), ("ar", "تذكرة العودة")), Required: required, MediaTypes: ["application/pdf"], MaxSizeKb: 100);

    [Theory]
    [InlineData("JM")]
    [InlineData("TT")]
    [InlineData("BB")]
    [InlineData("GY")]
    public void Seed_content_attachments_and_entries_are_valid_and_published(string country)
    {
        var seed = Seed(country);
        Assert.Empty(seed.Validate());
        Assert.True(seed.Content?.Summary?.ContainsKey("ar"));
        var publication = seed.ToPublication(new PlatformFeeSnapshot("VNTI service fee", 20, 30, "pilot-1"));
        Assert.Equal(seed.Content, publication.Content);
        Assert.Equal(seed.MaxEntries, publication.MaxEntries);
        Assert.Equal(20, publication.PlatformFee!.Amount);
    }

    [Fact]
    public void Content_and_attachment_rules_are_enforced()
    {
        var seed = Seed();
        Assert.Contains((seed with { Content = new ServiceContent(Summary: new LocalText("en", " ")) }).Validate(), p => p.Contains("content.summary", StringComparison.Ordinal));
        Assert.Contains((seed with { Content = new ServiceContent(Summary: new LocalText("en", new string('x', 601))) }).Validate(), p => p.Contains("at most 600", StringComparison.Ordinal));
        Assert.Contains((seed with { Content = new ServiceContent(Summary: new LocalText("fr", "Bonjour")) }).Validate(), p => p.Contains("default language 'en'", StringComparison.Ordinal));
        Assert.Empty((seed with { DefaultLanguage = "fr", Content = new ServiceContent(Summary: LocalText.Of(("fr", "Bonjour"), ("pt-BR", "Olá"))), Attachments = null, Lookups = null, Fees = [.. seed.Fees.Select(f => f with { Description = null })] }).Validate());
        Assert.Contains((seed with { Content = new ServiceContent(Summary: LocalText.Of(("en", "x"), ("EN_us", "y"))) }).Validate(), p => p.Contains("not a language code", StringComparison.Ordinal));
        Assert.Contains((seed with { Attachments = [Ticket() with { Code = "Bad Code" }] }).Validate(), p => p.Contains("lowercase", StringComparison.Ordinal));
        Assert.Contains((seed with { Attachments = [Ticket() with { MediaTypes = ["text/html"] }] }).Validate(), p => p.Contains("not supported", StringComparison.Ordinal));
        Assert.Contains((seed with { Attachments = [Ticket() with { MaxSizeKb = 6000 }] }).Validate(), p => p.Contains("maxSizeKb", StringComparison.Ordinal));
        Assert.Contains((seed with { Attachments = [Ticket(), Ticket()] }).Validate(), p => p.Contains("unique", StringComparison.Ordinal));
        Assert.Contains((seed with { MaxEntries = 0 }).Validate(), p => p.Contains("maxEntries", StringComparison.Ordinal));
        Assert.Empty((seed with { MaxEntries = 1, Attachments = [Ticket()] }).Validate());
    }

    [Fact]
    public void Intake_accepts_only_the_documents_asked_for_intact()
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(Pdf));
        var good = new AttachmentV1("return-ticket", "ticket.pdf", "application/pdf", Pdf.Length, hash, Convert.ToBase64String(Pdf));
        Assert.Null(SvcIntake.AttachmentProblem([Ticket()], [good]));
        Assert.Null(SvcIntake.AttachmentProblem([Ticket(required: false)], null));
        Assert.Contains("Missing documents: Return ticket", SvcIntake.AttachmentProblem([Ticket()], null), StringComparison.Ordinal);
        Assert.NotNull(SvcIntake.AttachmentProblem([Ticket()], [good with { Sha256 = new string('0', 64) }]));
        Assert.NotNull(SvcIntake.AttachmentProblem([Ticket()], [good with { MediaType = "image/png" }]));
        Assert.NotNull(SvcIntake.AttachmentProblem([Ticket()], [good, good]));
        Assert.NotNull(SvcIntake.AttachmentProblem([], [good]));
    }

    [Fact]
    public void Financial_files_are_accepted_unlisted_and_withheld_types_are_not_missing()
    {
        // ADR-063 (walkthrough item 12).
        var hash = Convert.ToHexStringLower(SHA256.HashData(Pdf));
        var statement = new AttachmentV1("bank-statement", "statement.pdf", "application/pdf", Pdf.Length, hash, Convert.ToBase64String(Pdf));
        Assert.NotNull(SvcIntake.AttachmentProblem([], [statement]));
        Assert.Null(SvcIntake.AttachmentProblem([], [statement], financialFiles: true));
        Assert.NotNull(SvcIntake.AttachmentProblem([], [statement with { Code = "family-photo" }], financialFiles: true));
        Assert.Contains("Missing documents", SvcIntake.AttachmentProblem([Ticket()], null), StringComparison.Ordinal);
        Assert.Null(SvcIntake.AttachmentProblem([Ticket()], null, ["return-ticket"]));
    }

    [Fact]
    public void A_delivered_package_keeps_the_list_of_documents_but_not_the_files()
    {
        var package = JsonSerializer.Serialize(new { draftId = Guid.Empty, attachments = new[] { new AttachmentV1("return-ticket", "t.pdf", "application/pdf", 3, "ab", "AAAA") } }, Vnti.Infra.Messaging.Outbox.JsonOptions);
        var stripped = OutboxRelay.WithoutAttachmentContent(package);
        Assert.NotNull(stripped);
        Assert.DoesNotContain("AAAA", stripped, StringComparison.Ordinal);
        Assert.Contains("return-ticket", stripped, StringComparison.Ordinal);
        Assert.Null(OutboxRelay.WithoutAttachmentContent("""{"draftId":"x"}"""));
    }

    [Fact]
    public void Entries_beyond_the_limit_are_discrepancies_each()
    {
        static MovementPoint At(string id, MovementDirection direction, int day) => new(id, direction, new DateTimeOffset(2026, 11, day, 10, 0, 0, TimeSpan.Zero), "UTC");
        MovementPoint[] events = [At("e1", MovementDirection.Entry, 1), At("x1", MovementDirection.Exit, 3), At("e2", MovementDirection.Entry, 10), At("x2", MovementDirection.Exit, 12), At("e3", MovementDirection.Entry, 20)];
        var single = StayCalculator.Evaluate(events, [], [], 30, 0, new StayRules(), Now, maxEntries: 1);
        Assert.Equal(["e2", "e3"], single.Discrepancies.Where(d => d.Kind == DiscrepancyKind.EntryLimitExceeded).Select(d => d.OccurrenceKey));
        Assert.DoesNotContain(StayCalculator.Evaluate(events, [], [], 30, 0, new StayRules(), Now).Discrepancies, d => d.Kind == DiscrepancyKind.EntryLimitExceeded);
    }

    [Fact]
    public void Fee_breakdown_matches_the_quote_and_shows_tax_and_the_platform_fee()
    {
        var seed = Seed();
        var definition = seed with { Fees = [.. seed.Fees.Select(f => f.Code == "base" ? f with { TaxRatePercent = 15 } : f)] };
        var version = ProductVersion.Create(Guid.CreateVersion7(), "JM", "JM-PRECLEARANCE", 1, "Visit", definition.ToJson(), "author", Now);
        var platform = new PlatformFee("JM", "JMD", 20, 30, "VNTI service fee", "VNTI-01", 15, "pilot-1");
        var breakdown = SvcProducts.Breakdown(version, definition, platform);

        Assert.Equal(39.13m, breakdown.Lines.Single(l => l.Code == "base").TaxIncluded);
        Assert.Equal(PlatformFee.LineCode, breakdown.PlatformLine!.Code);
        Assert.Equal(300 + 20, breakdown.Standard.Total);
        Assert.Equal(300 + 150 + 30, breakdown.Expedited!.Total);
        Assert.Equal(FeeCalculator.Quote(definition, false).Total + 20, breakdown.Standard.Total);

        var otherCurrency = SvcProducts.Breakdown(version, definition, platform with { Currency = "USD" });
        Assert.Null(otherCurrency.PlatformLine);
        Assert.NotNull(otherCurrency.PlatformNotApplied);
    }

    private static JsonElement Doc(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public void Rich_text_allows_formatting_and_refuses_anything_else()
    {
        const string ok = """{"type":"doc","content":[{"type":"heading","attrs":{"level":2},"content":[{"type":"text","text":"Fees"}]},{"type":"paragraph","content":[{"type":"text","marks":[{"type":"bold"},{"type":"link","attrs":{"href":"https://gov.example/fees","target":"_blank","rel":"noopener noreferrer nofollow","class":null}}],"text":"See"}]},{"type":"bulletList","content":[{"type":"listItem","content":[{"type":"paragraph","content":[{"type":"text","text":"One"}]}]}]}]}""";
        Assert.Empty(RichDocument.Validate(Doc(ok), "x"));
        Assert.Equal("Fees\nSee\nOne\n\n", RichDocument.PlainText(Doc(ok)));
        Assert.NotEmpty(RichDocument.Validate(Doc(ok.Replace("https://gov.example/fees", "javascript:alert(1)", StringComparison.Ordinal)), "x"));
        Assert.NotEmpty(RichDocument.Validate(Doc(ok.Replace("\"bold\"", "\"script\"", StringComparison.Ordinal)), "x"));
        Assert.NotEmpty(RichDocument.Validate(Doc(ok.Replace("\"bulletList\"", "\"iframe\"", StringComparison.Ordinal)), "x"));
        Assert.NotEmpty(RichDocument.Validate(Doc(ok.Replace("\"level\":2", "\"level\":2,\"onclick\":\"x\"", StringComparison.Ordinal)), "x"));
        Assert.NotEmpty(RichDocument.Validate(Doc(ok.Replace("\"level\":2", "\"level\":1", StringComparison.Ordinal)), "x"));
        Assert.NotEmpty(RichDocument.Validate(Doc("\"<p>html</p>\""), "x"));
        Assert.True(RichDocument.IsBlank(Doc("""{"type":"doc","content":[{"type":"paragraph"}]}""")));
    }

    [Fact]
    public void Home_refuses_a_publication_with_unsafe_content()
    {
        var seed = Seed();
        var bad = seed with { Content = new ServiceContent(Eligibility: new RichText { ["en"] = Doc("""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"x","marks":[{"type":"link","attrs":{"href":"javascript:alert(1)"}}]}]}]}""") }) };
        Assert.NotEmpty(bad.ToPublication().ContentProblems());
        Assert.Empty(seed.ToPublication().ContentProblems());
        Assert.Equal("رسوم التصريح", seed.Fees[0].LabelFor("ar"));
        Assert.Equal(seed.Fees[0].Label, seed.Fees[0].LabelFor("fr"));
    }
}
