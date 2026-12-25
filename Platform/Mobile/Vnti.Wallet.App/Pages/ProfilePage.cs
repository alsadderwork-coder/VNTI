using Vnti.Wallet.App.Services;
using Vnti.Wallet.Core.Forms;

namespace Vnti.Wallet.App.Pages;

/// <summary>The traveller's profile: personal details, passports with their chip status, and identity evidence outcomes.</summary>
public sealed class ProfilePage : ContentPage
{
    private readonly HomeApi _home;
    private readonly IServiceProvider _services;
    private readonly VerticalStackLayout _body = new() { Spacing = 14 };

    public ProfilePage(HomeApi home, IServiceProvider services)
    {
        _home = home;
        _services = services;
        Title = "Profile";
        Content = new ScrollView { Content = new VerticalStackLayout { Padding = 20, Children = { _body } } };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await Ui.LoadAsync(this, RefreshAsync);
    }

    private async Task RefreshAsync()
    {
        var profile = await _home.ProfileAsync(CancellationToken.None);
        _body.Children.Clear();
        _body.Children.Add(Ui.Hero(profile.Personal is { } p ? $"{p.GivenNames} {p.Surname}" : "Your profile", "VNTI profile", Describe(profile.Status)));
        _body.Children.Add(Ui.TitleWithChip("Status", profile.Status, Ui.ToneOf(profile.Status)));

        var details = new Button { Text = profile.Personal is null ? "Add personal details" : "Edit personal details", Style = profile.Personal is null ? null : Ui.Style("SecondaryButton") };
        details.Clicked += async (_, _) => await Navigation.PushAsync(new PersonalDetailsPage(_home, profile.Personal));
        _body.Children.Add(details);

        // ADR-077: one passport. Replaced and removed ones stay on the server's record, not on this page.
        var documents = profile.Documents.Where(d => d.Status == "Active").ToList();
        foreach (var document in documents)
        {
            _body.Children.Add(Ui.Card(
                Ui.TitleWithChip($"Passport {document.IssuingCountry} {document.NumberMasked}", document.Status, "Success"),
                Ui.Row("Expires", document.ExpiresOn.ToString("d MMM yyyy", System.Globalization.CultureInfo.CurrentCulture), muted: true),
                Ui.Row("Chip", document.ChipStatus, muted: true)));
        }

        var passport = new Button { Text = documents.Count == 0 ? "Add passport" : "Change passport" };
        passport.Clicked += async (_, _) => await Navigation.PushAsync(new AddPassportPage(_home, _services.GetRequiredService<IMrzScanner>(), profile.Personal));
        _body.Children.Add(passport);

        if (profile.Personal is not null && documents.Count > 0)
        {
            var verify = new Button { Text = "Verify identity (passport chip and selfie)" };
            verify.Clicked += async (_, _) => await Navigation.PushAsync(new VerifyIdentityPage(_home, _services.GetRequiredService<IPassportChipReader>(), _services.GetRequiredService<IIdentityCapture>(), profile.Personal));
            _body.Children.Add(verify);
        }

        if (profile.Evidence.Count > 0)
        {
            var checks = new List<IView> { Ui.SectionTitle("Checks") };
            foreach (var group in profile.Evidence.GroupBy(e => e.Kind))
            {
                var latest = group.OrderByDescending(e => e.ObservedAt).First();
                checks.Add(Ui.Row(latest.Kind, latest.Outcome, muted: latest.Outcome != "Passed"));
            }

            _body.Children.Add(Ui.Card([.. checks]));
        }
    }

    private static string Describe(string status) => status switch
    {
        "Active" => "verified, you can apply",
        "Incomplete" => "add your details and passport",
        "IdentityPending" => "verify your identity",
        "CorrectionRequired" => "a check did not pass; correct and verify again",
        "DuplicateReview" or "ContinuityReview" => "under review by the platform",
        "Suspended" => "suspended",
        _ => status,
    };
}

public sealed class PersonalDetailsPage : ContentPage
{
    public PersonalDetailsPage(HomeApi home, PersonalDetails? current)
    {
        Title = "Personal details";
        var given = new Entry { Text = current?.GivenNames };
        var surname = new Entry { Text = current?.Surname };
        var birth = new DatePicker { Date = current?.DateOfBirth.ToDateTime(TimeOnly.MinValue) ?? new DateTime(1990, 1, 1), MaximumDate = DateTime.Today };
        var nationality = new Entry { Text = current?.Nationality, MaxLength = 3, Placeholder = "JOR" };
        FormField[] fields =
        [
            FormField.Text("Given names", given, v => FieldRules.Required(v, "Enter your given names."), hint: "All given names, as printed in the passport."),
            FormField.Text("Surname", surname, v => FieldRules.Required(v, "Enter your surname."), hint: "As printed in the passport."),
            new FormField("Date of birth", birth, required: true, () => birth.Date is null ? "Select your date of birth." : null),
            FormField.Text("Nationality", nationality, v => FieldRules.CountryCode(v, "Enter your nationality."), hint: "The 3 letters printed in the passport."),
        ];
        var visited = new CheckBox();
        var visitedRow = new HorizontalStackLayout { Spacing = 8, Children = { visited, new Label { Text = $"My country is not a member; {AppSettings.HomeCountry} is the member country I visited last.", VerticalOptions = LayoutOptions.Center } } };
        // ADR-034: never visited a member; destinations verify the traveller themselves.
        var first = new CheckBox();
        var firstRow = new HorizontalStackLayout { Spacing = 8, Children = { first, new Label { Text = $"My country is not a member and I have never visited one; {AppSettings.HomeCountry} is the first I will visit.", VerticalOptions = LayoutOptions.Center } } };
        visited.CheckedChanged += (_, e) => { if (e.Value) { first.IsChecked = false; } };
        first.CheckedChanged += (_, e) => { if (e.Value) { visited.IsChecked = false; } };
        var save = new Button { Text = "Save" };
        save.Clicked += async (_, _) => await Ui.RunAsync(this, save, async () =>
        {
            if (!await FormField.CheckAsync(fields))
            {
                return;
            }

            await home.SavePersonalAsync(new PersonalDetails(given.Text?.Trim() ?? string.Empty, surname.Text?.Trim() ?? string.Empty, DateOnly.FromDateTime(birth.Date ?? DateTime.Today), nationality.Text?.Trim().ToUpperInvariant() ?? string.Empty, visited.IsChecked, first.IsChecked), CancellationToken.None);
            await Navigation.PopAsync();
        });
        Content = Ui.Page([.. fields, visitedRow, firstRow, save]);
    }
}
