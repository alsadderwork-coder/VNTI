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
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Notifications;

/// <summary>
/// Home texts for traveller e-mails in English and Arabic, and the choice between a destination's own
/// rendered text and the home's built-in text (FR-NOT-002). The Arabic drafts need a native-speaking
/// review before real use (hand-over A12).
/// </summary>
public static class TravellerNotices
{
    public static string Normalise(string? language) =>
        language is not null && NotificationTemplateRules.Languages.Contains(language) ? language : "en";

    public static (string Subject, string Body) VerificationCode(string language, string code, int minutes) => Normalise(language) switch
    {
        "ar" => ("رمز التحقق من VNTI", $"رمز التحقق الخاص بك هو {code}. تنتهي صلاحيته خلال {minutes} دقيقة."),
        _ => ("Your VNTI verification code", $"Your verification code is {code}. It expires in {minutes} minutes."),
    };

    public static (string Subject, string Body) PasswordResetCode(string language, string code, int minutes) => Normalise(language) switch
    {
        "ar" => ("إعادة تعيين كلمة مرور VNTI", $"طلب أحدهم إعادة تعيين كلمة مرور حسابك. رمزك هو {code}. تنتهي صلاحيته خلال {minutes} دقيقة ويُستخدم مرة واحدة. إن لم تكن أنت، تجاهل هذه الرسالة؛ تبقى كلمة مرورك كما هي."),
        _ => ("Reset your VNTI password", $"Someone asked to reset the password of your account. Your code is {code}. It expires in {minutes} minutes and works once. If it was not you, ignore this message; your password stays as it is."),
    };

    public static (string Subject, string Body) WalletCode(string language, string code, string reference) => Normalise(language) switch
    {
        "ar" => ("رمز إضافة التصريح إلى المحفظة", $"رمز إضافة التصريح {reference} إلى محفظتك هو {code}. لا تشارك هذا الرمز مع أحد."),
        _ => ("Your code to add an authorisation to your wallet", $"The code to add authorisation {reference} to your wallet is {code}. Do not share this code."),
    };

    /// <summary>
    /// The destination's e-mail text in the traveller's language, else its English text, else the home's
    /// built-in text. Returns the template version used, or null for the built-in text.
    /// </summary>
    public static (string Subject, string Body, int? TemplateVersion) ForStatus(string language, IReadOnlyList<RenderedNotice>? notices, string reference, string destination, string status, string? nextAction)
    {
        var email = (notices ?? []).Where(n => n.Channel == NotificationTemplateRules.Email).ToList();
        var primary = language?.Split('-')[0];
        var chosen = email.FirstOrDefault(n => n.Language == language)
            ?? email.FirstOrDefault(n => n.Language.Split('-')[0] == primary)
            ?? email.FirstOrDefault(n => n.Language == "en");
        language = Normalise(language);
        if (chosen is not null)
        {
            return (chosen.Subject, chosen.Body, chosen.TemplateVersion);
        }

        return language switch
        {
            "ar" => ($"الطلب {reference}: {status}", $"أصبح طلبك إلى {destination} بحالة {status}. {nextAction}".Trim(), null),
            _ => ($"Application {reference}: {status}", $"Your application to {destination} is now {status}. {nextAction}".Trim(), null),
        };
    }
}
