using System.Globalization;
using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Pages;

/// <summary>One submission, one independent application per chosen destination (ADR-021). Fees come from each destination's catalogue.</summary>
public sealed class ApplyPage : ContentPage
{
    private readonly HomeApi _home;
    private readonly VerticalStackLayout _products = new() { Spacing = 12 };
    private readonly List<(CatalogueItem Item, CheckBox Selected, Switch Expedite, Switch Priority, Dictionary<string, Entry> Answers)> _rows = [];

    public ApplyPage(HomeApi home)
    {
        _home = home;
        Title = "Apply";
        var consent = new CheckBox();
        var submit = new Button { Text = "Submit applications" };
        submit.Clicked += async (_, _) => await Ui.RunAsync(this, submit, async () =>
        {
            var items = _rows.Where(r => r.Selected.IsChecked).Select(r => new SubmissionItem(
                r.Item.Destination,
                r.Item.ProductCode,
                r.Expedite.IsToggled,
                r.Answers.ToDictionary(a => a.Key, a => a.Value.Text?.Trim() ?? string.Empty),
                r.Priority.IsToggled)).ToList();
            if (items.Count == 0)
            {
                await DisplayAlertAsync("Choose a destination", "Select at least one authorisation.", "OK");
                return;
            }

            if (!consent.IsChecked)
            {
                await DisplayAlertAsync("Consent needed", "Each destination receives your profile and answers only with your consent.", "OK");
                return;
            }

            // ADR-037: where the home country seals answers, the app seals them here, so they leave the phone readable
            // only by the destination. The key comes from the home service (pinning country roots in the app is O13).
            var keys = await _home.AnswerKeysAsync(CancellationToken.None);
            if (keys.SealedAnswers)
            {
                items = items.Select(i => keys.Keys.FirstOrDefault(k => k.Country == i.Destination) is { } key
                    ? i with { Answers = [], SealedAnswers = Vnti.Credentials.SealedAnswers.Seal(i.ProductCode, i.Answers, key.Jwk) }
                    : i).ToList();
            }

            await _home.SubmitAsync(items, CancellationToken.None);
            await DisplayAlertAsync("Submitted", "Each destination now handles its own application. Pay the fees from Applications.", "OK");
            await Shell.Current.GoToAsync("//applications");
        });

        // ADR-028: choosing every destination is one tap; nothing is sent until the traveller submits with consent.
        var selectAll = new Button { Text = "Select all destinations", BackgroundColor = Colors.Transparent, TextColor = Colors.DarkBlue, HorizontalOptions = LayoutOptions.Start };
        selectAll.Clicked += (_, _) =>
        {
            foreach (var row in _rows)
            {
                row.Selected.IsChecked = true;
            }
        };

        Content = Ui.Page(
            Ui.Note("Each destination decides independently under its own law. A grant from one is not a grant from another."),
            selectAll,
            _products,
            new HorizontalStackLayout { Spacing = 8, Children = { consent, new Label { Text = "I consent to sending my verified profile and answers to the destinations I selected. The service of the country where I registered sends them for me and can see which destinations I apply to and what I send.", VerticalOptions = LayoutOptions.Center, WidthRequest = 280 } } },
            submit);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_rows.Count == 0)
        {
            await Ui.RunAsync(this, null, LoadAsync);
        }
    }

    private async Task LoadAsync()
    {
        foreach (var item in await _home.CatalogueAsync(CancellationToken.None))
        {
            var selected = new CheckBox();
            var expedite = new Switch { IsVisible = item.Publication.ExpediteAvailable };
            var priority = new Switch();
            var answers = item.Publication.Questions.ToDictionary(q => q.Id, q => Ui.Field(q.Label + (q.Required ? "" : " (optional)"), keyboard: q.Kind == "number" ? Keyboard.Numeric : Keyboard.Default));
            var questions = new VerticalStackLayout { Spacing = 6, IsVisible = false };
            foreach (var (id, entry) in answers)
            {
                if (item.Publication.Questions.First(q => q.Id == id).Kind == "date")
                {
                    entry.Placeholder += " (yyyy-mm-dd)";
                }

                questions.Children.Add(entry);
            }

            if (item.Publication.ExpediteAvailable)
            {
                questions.Children.Add(new HorizontalStackLayout { Spacing = 8, Children = { expedite, new Label { Text = "Expedited processing (extra fee)", VerticalOptions = LayoutOptions.Center } } });
            }

            questions.Children.Add(new HorizontalStackLayout { Spacing = 8, Children = { priority, new Label { Text = "Handle this destination first among my applications", VerticalOptions = LayoutOptions.Center } } });
            selected.CheckedChanged += (_, e) => questions.IsVisible = e.Value;
            var fees = string.Join(", ", item.Publication.Fees.Select(f => $"{f.Label} {f.Amount.ToString("0.##", CultureInfo.InvariantCulture)} {item.Publication.Currency}"));
            _products.Children.Add(Ui.Card(
                new HorizontalStackLayout { Spacing = 8, Children = { selected, new Label { Text = $"{item.Name} ({item.Destination})", FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center } } },
                Ui.Note(item.Publication.Description),
                Ui.Note($"Valid {item.Publication.ValidityDays} days, stays up to {item.Publication.MaxStayDays} days. Fees: {fees}"),
                questions));
            _rows.Add((item, selected, expedite, priority, answers));
        }
    }
}
