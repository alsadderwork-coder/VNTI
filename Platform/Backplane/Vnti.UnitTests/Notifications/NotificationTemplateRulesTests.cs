using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Notifications;
using Vnti.Infra.Integration;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Cards;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.UnitTests.Notifications;

public sealed class NotificationTemplateRulesTests
{
    [Fact]
    public void Only_known_placeholders_are_allowed()
    {
        NotificationTemplateRules.Validate("Granted", "en", "email", "Application {applicationNumber}", "Now {status}. {nextAction}");
        var problem = Assert.Throws<ServiceProblemException>(() => NotificationTemplateRules.Validate("Granted", "en", "email", "Reason {reasonCode}", "x"));
        Assert.Contains("reasonCode", problem.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Unknown", "en", "email")]
    [InlineData("Granted", "French", "email")]
    [InlineData("Granted", "en", "sms")]
    [InlineData("Draft", "en", "email")]
    public void Unknown_event_language_or_channel_is_refused(string eventKey, string language, string channel) =>
        Assert.Throws<ServiceProblemException>(() => NotificationTemplateRules.Validate(eventKey, language, channel, "Subject", "Body"));

    [Fact]
    public void Subject_must_be_one_line()
    {
        Assert.Throws<ServiceProblemException>(() => NotificationTemplateRules.Validate("default", "en", "email", "two\nlines", "Body"));
        Assert.Throws<ServiceProblemException>(() => NotificationTemplateRules.Validate("default", "en", "email", "Subject", " "));
    }

    [Fact]
    public void Render_fills_placeholders_and_empties_missing_ones()
    {
        var text = NotificationTemplateRules.Render("Now {status}. {nextAction}", new Dictionary<string, string?> { ["status"] = "Granted", ["nextAction"] = null });
        Assert.Equal("Now Granted.", text);
    }

    [Fact]
    public void Home_picks_traveller_language_then_English_then_built_in_text()
    {
        RenderedNotice[] notices = [new("en", "email", "EN subject", "EN body", 3), new("ar", "email", "AR subject", "AR body", 1)];
        Assert.Equal(("AR subject", "AR body", (int?)1), TravellerNotices.ForStatus("ar", notices, "TT-1", "TT", DraftStatus.Granted, null));
        Assert.Equal(("EN subject", "EN body", (int?)3), TravellerNotices.ForStatus("ar", [notices[0]], "TT-1", "TT", DraftStatus.Granted, null));
        var builtIn = TravellerNotices.ForStatus("ar", [], "TT-1", "TT", DraftStatus.Granted, null);
        Assert.Null(builtIn.TemplateVersion);
        Assert.StartsWith("الطلب TT-1", builtIn.Subject, StringComparison.Ordinal);
        Assert.Equal("en", TravellerNotices.Normalise("xx"));
        RenderedNotice[] creole = [notices[0], new("ht", "email", "HT subject", "HT body", 2)];
        Assert.Equal("HT subject", TravellerNotices.ForStatus("ht", creole, "HT-1", "HT", DraftStatus.Granted, null).Subject);
        NotificationTemplateRules.Validate("Granted", "ht", "email", "Subject", "Body");
    }
}
