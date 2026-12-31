using System.Security.Cryptography;
using System.Text.Json;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services.Operator;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Services.Operator;

namespace Vnti.UnitTests.Operator;

/// <summary>ADR-073: node to operator signatures, ledger spreading, statements, shared content checks and signing.</summary>
public sealed class OperatorCollectionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_node_call_verifies_only_with_the_country_secret_the_same_request_and_a_fresh_time()
    {
        const string body = "{\"orderId\":\"x\"}";
        var header = OperatorWire.Header("jm-secret", Now, "POST", "/operator/v1/checkouts", body);

        Assert.True(OperatorWire.Verify(header, "jm-secret", Now.AddMinutes(1), "POST", "/operator/v1/checkouts", body));
        Assert.False(OperatorWire.Verify(header, "tt-secret", Now, "POST", "/operator/v1/checkouts", body));
        Assert.False(OperatorWire.Verify(header, "jm-secret", Now, "POST", "/operator/v1/payments/records", body));
        Assert.False(OperatorWire.Verify(header, "jm-secret", Now, "POST", "/operator/v1/checkouts", body + " "));
        Assert.False(OperatorWire.Verify(header, "jm-secret", Now.AddMinutes(6), "POST", "/operator/v1/checkouts", body));
        Assert.False(OperatorWire.Verify(null, "jm-secret", Now, "POST", "/operator/v1/checkouts", body));
    }

    [Fact]
    public void A_forwarded_event_carries_the_nodes_own_webhook_signature()
    {
        const string body = "{\"eventId\":\"e1\"}";
        var header = OperatorWire.WebhookHeader("jm-secret", Now, body);
        Assert.True(OperatorWire.VerifyWebhook(header, "jm-secret", Now, body));
        Assert.False(OperatorWire.VerifyWebhook(header, "jm-secret", Now, "{}"));

        // The node checks t.body with HMAC-SHA256, the scheme of its payment provider.
        var parts = header.Split(',');
        var t = parts[0][2..];
        var expected = Convert.ToHexStringLower(HMACSHA256.HashData("jm-secret"u8.ToArray(), System.Text.Encoding.UTF8.GetBytes($"{t}.{body}")));
        Assert.Equal($"v1={expected}", parts[1]);
    }

    [Fact]
    public void Amounts_spread_over_the_charged_lines_in_proportion_and_add_up_exactly()
    {
        CheckoutLine[] lines =
        [
            new("fee", "Fee", "government", "4001", 100m, 15m),
            new("vnti-service-fee", "Service fee", "platform", null, 20m, null),
            new("waived", "Waived", "government", null, 0m, null),
        ];

        var collected = SvcOperatorPayments.Spread(lines, 120m);
        Assert.Equal([100m, 20m], collected.Select(s => s.Amount));

        var returned = SvcOperatorPayments.Spread(lines, -50m);
        Assert.Equal(-50m, returned.Sum(s => s.Amount));
        Assert.Equal(-41.67m, returned[0].Amount);
        Assert.Equal(-8.33m, returned[1].Amount);

        Assert.Equal("platform", SvcOperatorPayments.RecipientOf("platform"));
        Assert.Equal("government", SvcOperatorPayments.RecipientOf("member:TT"));
        Assert.Equal(13.04m, SvcOperatorPayments.IncludedTax(100m, 15m));
    }

    [Fact]
    public void A_statement_nets_collections_and_charge_backs_by_recipient_and_line()
    {
        OperatorLedgerEntry Row(Guid payment, string kind, string line, string recipient, decimal amount) =>
            OperatorLedgerEntry.Create(Guid.NewGuid(), payment, "JM", kind, line, recipient, null, amount, 0m, "JMD", "ref", Now);

        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        OperatorLedgerEntry[] rows =
        [
            Row(p1, OperatorLedgerKinds.Collected, "fee", "government", 100m),
            Row(p1, OperatorLedgerKinds.Collected, "vnti-service-fee", "platform", 20m),
            Row(p2, OperatorLedgerKinds.Collected, "fee", "government", 100m),
            Row(p2, OperatorLedgerKinds.Collected, "vnti-service-fee", "platform", 20m),
            Row(p2, OperatorLedgerKinds.ChargedBack, "fee", "government", -100m),
            Row(p2, OperatorLedgerKinds.ChargedBack, "vnti-service-fee", "platform", -20m),
        ];

        var body = SvcOperatorSettlement.Body("JM", "JMD", rows);
        Assert.Equal(100m, body.GovernmentNet);
        Assert.Equal(20m, body.PlatformNet);
        Assert.Equal(2, body.Payments);
        var fee = Assert.Single(body.Lines, l => l.LineCode == "fee");
        Assert.Equal(200m, fee.Collected);
        Assert.Equal(-100m, fee.ChargedBack);
        Assert.Equal(100m, fee.Net);
    }

    [Fact]
    public void Shared_content_needs_english_and_bounded_sections()
    {
        var good = new SharedContent(
            new SharedHero(new Dictionary<string, string> { ["en"] = "Travel pre-cleared", ["ar"] = "سافر بموافقة مسبقة" }, null),
            [new SharedStep(new Dictionary<string, string> { ["en"] = "Build your profile" }, null)],
            [new SharedQuestion(new Dictionary<string, string> { ["en"] = "Is this a visa?" }, new Dictionary<string, string> { ["en"] = "No." })],
            [new SharedNotice(new Dictionary<string, string> { ["en"] = "Maintenance on Sunday" }, null, "warning")],
            JsonDocument.Parse("{\"countries\":[]}").RootElement);
        Assert.Empty(good.Problems());

        var noEnglish = good with { Hero = new SharedHero(new Dictionary<string, string> { ["ar"] = "عنوان" }, null) };
        Assert.NotEmpty(noEnglish.Problems());

        var badLevel = good with { Notices = [new SharedNotice(new Dictionary<string, string> { ["en"] = "x" }, null, "danger")] };
        Assert.Contains(badLevel.Problems(), p => p.Contains("level", StringComparison.Ordinal));

        var badData = good with { PotentialCountries = JsonDocument.Parse("[1,2]").RootElement };
        Assert.Contains(badData.Problems(), p => p.Contains("Potential countries", StringComparison.Ordinal));

        var tooMany = good with { Steps = Enumerable.Range(0, SharedContent.MaxSteps + 1).Select(_ => good.Steps![0]).ToList() };
        Assert.NotEmpty(tooMany.Problems());

        var hidden = good.Without(["questions", "hero"]);
        Assert.Null(hidden.Hero);
        Assert.Empty(hidden.Questions!);
        Assert.Single(hidden.Steps!);
    }

    [Fact]
    public void The_terms_keep_their_version_until_their_text_changes()
    {
        static SharedContent With(string text) => SharedContent.Empty with { Terms = new SharedTerms(new Dictionary<string, string> { ["en"] = text }) };
        var first = With("You agree.").Numbered(null, 1);
        Assert.Equal(1, first.Terms!.Version);
        Assert.Equal(1, With("You agree.").Numbered(first, 2).Terms!.Version);
        Assert.Equal(3, With("You agree to more.").Numbered(first, 3).Terms!.Version);
        Assert.Null(SharedContent.Empty.Numbered(first, 4).Terms);
        Assert.NotEmpty((SharedContent.Empty with { Terms = new SharedTerms(new Dictionary<string, string> { ["ar"] = "نص" }) }).Problems());
    }

    [Fact]
    public void Only_content_signed_with_the_pinned_operator_key_verifies()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var content = SharedContent.Empty with { Hero = new SharedHero(new Dictionary<string, string> { ["en"] = "Hello" }, null) };
        var jws = SharedContentSigning.Sign(new SharedContentPayload(3, Now, content), key);

        var payload = SharedContentSigning.Verify(jws, key);
        Assert.NotNull(payload);
        Assert.Equal(3, payload.Version);
        Assert.Equal("Hello", payload.Content.Hero!.Title!["en"]);

        Assert.Null(SharedContentSigning.Verify(jws, other));
        var parts = jws.Split('.');
        var tampered = SharedContentSigning.Sign(new SharedContentPayload(4, Now, content), key).Split('.')[1];
        Assert.Null(SharedContentSigning.Verify($"{parts[0]}.{tampered}.{parts[2]}", key));
        Assert.Null(SharedContentSigning.Verify("not-a-jws", key));
    }

    [Fact]
    public void One_payment_for_every_country_is_no_longer_offered()
    {
        Assert.True(PaymentModes.IsOffered(PaymentModes.PerCountry));
        Assert.False(PaymentModes.IsOffered(PaymentModes.OnePayment));
        Assert.True(PaymentModes.IsKnown(PaymentModes.OnePayment));
        Assert.True(FeeCollectionMode.IsKnown("operator"));
        Assert.False(FeeCollectionMode.IsKnown("hub"));
    }
}
