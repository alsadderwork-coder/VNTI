using System.Globalization;
using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// One destination's service as the destination published it (ADR-040): summary, fees breakdown, documents to attach,
/// number of entries, eligibility, how to apply, processing and questions, in the reader's language where the
/// destination translated it. The content is the destination's; the app only draws it.
/// </summary>
public sealed class ServiceDetailPage : ContentPage
{
    public ServiceDetailPage(CatalogueItem item, Action onApply)
    {
        var p = item.Publication;
        var lang = p.DefaultLanguage;
        Title = item.Name;

        var apply = new Button { Text = "Apply for this service" };
        apply.Clicked += async (_, _) =>
        {
            onApply();
            await Navigation.PopAsync();
        };

        var facts = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, JustifyContent = Microsoft.Maui.Layouts.FlexJustify.Start };
        foreach (var fact in Facts(p))
        {
            facts.Children.Add(Ui.Chip(fact));
        }

        var children = new List<IView>
        {
            Ui.Hero(item.Name, Countries.Name(item.Destination), RichContent.Text(p.Content?.Summary, lang, p.Description)),
            facts,
            Fees(p),
        };
        if (p.Attachments is { Count: > 0 } documents)
        {
            children.Add(Documents(documents, lang));
        }

        foreach (var (title, doc) in new[] { ("Who can apply", p.Content?.Eligibility), ("How to apply", p.Content?.HowToApply), ("Processing", p.Content?.Processing) })
        {
            if (RichContent.Section(title, doc, lang) is { } section)
            {
                children.Add(section);
            }
        }

        if (p.Content?.Faq is { Count: > 0 } faq)
        {
            children.Add(Faq(faq, lang));
        }

        children.Add(Ui.Note("Each destination decides independently under its own law. This page is the destination's own published information."));
        children.Add(apply);
        Content = Ui.Page([.. children]);
    }

    internal static IEnumerable<string> Facts(Publication p)
    {
        if (p.Kind == "laneEnrolment")
        {
            yield return "Lane enrolment";
        }

        yield return $"Valid {p.ValidityDays} days";
        if (p.MaxStayDays > 0)
        {
            yield return $"Stay up to {p.MaxStayDays} days";
        }

        yield return p.MaxEntries switch
        {
            null => "Multiple entries",
            1 => "Single entry",
            var n => $"Up to {n} entries",
        };
        if (p.ExpediteAvailable)
        {
            yield return "Expedited available";
        }
    }

    internal static View Fees(Publication p)
    {
        var rows = new VerticalStackLayout { Spacing = 6 };
        foreach (var fee in p.Fees)
        {
            var label = RichContent.Text(fee.Labels, p.DefaultLanguage, fee.Label) + (fee.AppliesWhen == "expedited" ? " (if expedited)" : string.Empty);
            rows.Children.Add(Ui.Row(label, Money(fee.Amount, p.Currency), muted: fee.AppliesWhen == "expedited"));
            if (RichContent.Text(fee.Description, p.DefaultLanguage) is { Length: > 0 } description)
            {
                rows.Children.Add(Ui.Note(description));
            }

            if (fee.ExemptNationalities is { Count: > 0 } exempt)
            {
                rows.Children.Add(Ui.Note("Not charged to nationals of " + string.Join(", ", exempt.Select(Countries.Name))));
            }
        }

        if (p.PlatformFee is { } platform)
        {
            rows.Children.Add(Ui.Row(platform.Label + " (service)", Money(platform.Amount, p.Currency)));
        }

        var standard = p.Fees.Where(f => f.AppliesWhen == "always").Sum(f => f.Amount) + (p.PlatformFee?.Amount ?? 0);
        rows.Children.Add(new BoxView { HeightRequest = 1, Color = Ui.Color("Outline", Colors.LightGray) });
        rows.Children.Add(Ui.Row("Total, standard processing", Money(standard, p.Currency), bold: true));
        return Ui.Card(Ui.SectionTitle("Fees"), rows, Ui.Note("The amount due is confirmed after you submit. Fees are paid to the destination."));
    }

    private static View Documents(IReadOnlyList<AttachmentRequirement> documents, string? lang)
    {
        var list = new VerticalStackLayout { Spacing = 10 };
        foreach (var d in documents)
        {
            var formats = string.Join(", ", d.Accepted.Select(Short));
            list.Children.Add(new VerticalStackLayout
            {
                Spacing = 2,
                Children =
                {
                    new Label { Text = RichContent.Text(d.Label, lang, d.Code) + (d.Required ? string.Empty : " (optional)"), FontAttributes = FontAttributes.Bold },
                    Ui.Note(RichContent.Text(d.Hint, lang)),
                    Ui.Note($"{formats}, up to {d.MaxSizeKb.ToString(CultureInfo.InvariantCulture)} KB"),
                },
            });
        }

        return Ui.Card(Ui.SectionTitle("Documents to attach"), list);
    }

    private static View Faq(IReadOnlyList<FaqItem> faq, string? lang)
    {
        var list = new VerticalStackLayout { Spacing = 8 };
        foreach (var item in faq)
        {
            var answer = RichContent.View(Vnti.Wallet.Core.Content.RichBlocks.Pick(item.Answer, RichContent.Language, lang), RichContent.ShownLanguage(item.Answer, lang));
            answer.IsVisible = false;
            var question = new Button { Text = RichContent.Text(item.Question, lang), Style = Ui.Style("LinkButton"), HorizontalOptions = LayoutOptions.Fill };
            question.Clicked += (_, _) => answer.IsVisible = !answer.IsVisible;
            list.Children.Add(question);
            list.Children.Add(answer);
        }

        return Ui.Card(Ui.SectionTitle("Questions"), list);
    }

    internal static string Money(decimal amount, string currency) => $"{amount.ToString("#,0.##", CultureInfo.CurrentCulture)} {currency}";

    internal static string Short(string mediaType) => mediaType switch
    {
        "application/pdf" => "PDF",
        "image/jpeg" => "JPEG",
        "image/png" => "PNG",
        _ => mediaType,
    };
}
