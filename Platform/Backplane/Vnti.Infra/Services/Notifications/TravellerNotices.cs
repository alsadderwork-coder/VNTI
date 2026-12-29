using Vnti.Core.Domain.Enums;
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

    /// <summary>ADR-079: the officer's decision on a passport without a chip. The note is the officer's own text.</summary>
    public static (string Subject, string Body) PassportCheck(string language, DocumentReviewStatus status, string? note)
    {
        var (subject, body) = (Normalise(language), status) switch
        {
            ("ar", DocumentReviewStatus.Accepted) => ("تم قبول جواز سفرك", "تحقق موظف من صورة جواز سفرك. اكتمل التحقق من هويتك ويمكنك متابعة طلبك."),
            ("ar", DocumentReviewStatus.PictureRequested) => ("نحتاج صورة جديدة لجواز سفرك", "لم يتمكن الموظف من استخدام صورة جواز سفرك. أضف صورة جديدة وأعد التحقق من الهوية."),
            ("ar", _) => ("لم يُقبل جواز سفرك", "لم يقبل الموظف هذا الجواز. أضف جواز سفر آخر أو تواصل مع الدعم."),
            (_, DocumentReviewStatus.Accepted) => ("Your passport was accepted", "An officer checked the picture of your passport. Your identity check is complete and you can continue your application."),
            (_, DocumentReviewStatus.PictureRequested) => ("We need a new picture of your passport", "The officer could not use the picture of your passport. Add a new one and repeat the identity check."),
            _ => ("Your passport was not accepted", "The officer did not accept this passport. Add another passport or contact support."),
        };
        return (subject, note is null ? body : $"{body}\n\n{note}");
    }

    /// <summary>ADR-084: the payment of an application the traveller had discarded arrived.</summary>
    public static (string Subject, string Body) PaidAfterDiscard(string language, string destination, bool reopened) => (Normalise(language), reopened) switch
    {
        ("ar", true) => ("طلبك مفتوح من جديد", $"وصلت دفعة الطلب الذي ألغيته. الرسوم غير قابلة للاسترداد، لذلك أُعيد فتح الطلب مدفوعاً لدى {destination}."),
        ("ar", false) => ("وصلت دفعة لطلب ملغى", $"وصلت دفعة طلب ألغيته لدى {destination}. لديك طلب آخر، لذلك يبقى الطلب الملغى مغلقاً. الرسوم غير قابلة للاسترداد. تواصل مع {destination} بشأن هذه الدفعة."),
        (_, true) => ("Your application is open again", $"The payment for the application you discarded arrived. The fee is not refundable, so the application is open again at {destination}, as paid."),
        _ => ("A payment arrived for a discarded application", $"The payment for an application you discarded arrived at {destination}. You have another application, so the discarded one stays closed. The fee is not refundable. Contact {destination} about this payment."),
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
