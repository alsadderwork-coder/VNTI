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
    public static (string Subject, string Body, int? TemplateVersion) ForStatus(string language, IReadOnlyList<RenderedNotice>? notices, string reference, string destination, DraftStatus status, string? nextAction, DateOnly? suspendedUntil = null, bool reinstated = false)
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

        // ADR-094: a change of an approval has its own text, not "your application is now ...".
        var day = suspendedUntil?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        (string Subject, string Body)? own = (status, language) switch
        {
            (DraftStatus.Suspended, "ar") => ($"عُلّقت موافقة {destination}", $"علّقت {destination} موافقتك {reference}{(day is null ? string.Empty : $" حتى نهاية يوم {day}")}. لا يمكنك السفر بهذه الموافقة ما دامت معلّقة، والرحلات المصرّح بها بموجبها لم تعد مصرّحاً بها. افتح VNTI لمعرفة التفاصيل."),
            (DraftStatus.Suspended, _) => ($"Your approval for {destination} is suspended", $"{destination} suspended your approval {reference}{(day is null ? string.Empty : $" until the end of {day}")}. You cannot travel on it while it is suspended, and trips cleared under it are no longer cleared. Open VNTI to see the details."),
            (DraftStatus.Revoked, "ar") => ($"أُلغيت موافقة {destination}", $"ألغت {destination} موافقتك {reference}. لم تعد صالحة للسفر، والرحلات المصرّح بها بموجبها لم تعد مصرّحاً بها. افتح VNTI لمعرفة التفاصيل."),
            (DraftStatus.Revoked, _) => ($"Your approval for {destination} was revoked", $"{destination} revoked your approval {reference}. It is no longer valid for travel, and trips cleared under it are no longer cleared. Open VNTI to see the details."),
            (DraftStatus.Granted, "ar") when reinstated => ($"موافقة {destination} صالحة من جديد", $"انتهى تعليق موافقتك {reference} لدى {destination}، وهي صالحة من جديد. تُفحص رحلاتك القادمة مرة أخرى؛ افتح «رحلاتي» قبل السفر."),
            (DraftStatus.Granted, _) when reinstated => ($"Your approval for {destination} is valid again", $"The suspension of your approval {reference} for {destination} has ended and it is valid again. Your coming trips are checked again; open My trips before you travel."),
            _ => null,
        };
        if (own is { } text)
        {
            return (text.Subject, text.Body, null);
        }

        var name = StatusName(status, language);
        return language switch
        {
            // The next step is written in English by the destination; the Arabic e-mail points to the page instead.
            "ar" => ($"الطلب {reference}: {name}", $"حالة طلبك إلى {destination} الآن: {name}. افتح VNTI لمعرفة التفاصيل.", null),
            _ => ($"Application {reference}: {name}", $"Your application to {destination} is now: {name}. {nextAction}".Trim(), null),
        };
    }

    /// <summary>The status as the traveller reads it in the app and the portal.</summary>
    public static string StatusName(DraftStatus status, string language) => (status, Normalise(language)) switch
    {
        (DraftStatus.Submitting or DraftStatus.Submitted, "ar") => "أُرسل",
        (DraftStatus.Submitting or DraftStatus.Submitted, _) => "Submitted",
        (DraftStatus.PaymentRequired, "ar") => "الدفع مطلوب",
        (DraftStatus.PaymentRequired, _) => "Payment required",
        (DraftStatus.InAssessment, "ar") => "قيد المراجعة",
        (DraftStatus.InAssessment, _) => "Under review",
        (DraftStatus.InformationRequested, "ar") => "معلومات مطلوبة",
        (DraftStatus.InformationRequested, _) => "Information requested",
        (DraftStatus.Resubmitted, "ar") => "أُعيد إرساله",
        (DraftStatus.Resubmitted, _) => "Resubmitted",
        (DraftStatus.UnderReconsideration, "ar") => "قيد إعادة النظر",
        (DraftStatus.UnderReconsideration, _) => "Under reconsideration",
        (DraftStatus.Granted, "ar") => "تمت الموافقة",
        (DraftStatus.Granted, _) => "Approved",
        (DraftStatus.Refused, "ar") => "مرفوض",
        (DraftStatus.Refused, _) => "Refused",
        (DraftStatus.NotAccepted, "ar") => "لم يُقبل",
        (DraftStatus.NotAccepted, _) => "Not accepted",
        (DraftStatus.Withdrawn, "ar") => "مسحوب",
        (DraftStatus.Withdrawn, _) => "Withdrawn",
        (DraftStatus.Expired, "ar") => "منتهي الصلاحية",
        (DraftStatus.Expired, _) => "Expired",
        (DraftStatus.Suspended, "ar") => "معلّق",
        (DraftStatus.Revoked, "ar") => "ملغى",
        (DraftStatus.RequiresRelink, "ar") => "يلزم ربط جواز السفر الجديد",
        (DraftStatus.RequiresRelink, _) => "New passport must be linked",
        (DraftStatus.WaitingForApproval, "ar") => "بانتظار الموافقة الأولى",
        (DraftStatus.WaitingForApproval, _) => "Waiting for the first approval",
        (DraftStatus.NotForwarded, "ar") => "لم يُرسل",
        (DraftStatus.NotForwarded, _) => "Not sent",
        _ => status.ToString(),
    };
}
