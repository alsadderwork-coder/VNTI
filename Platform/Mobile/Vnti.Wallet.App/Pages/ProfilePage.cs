using Vnti.Wallet.App.Services;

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
        await Ui.RunAsync(this, null, RefreshAsync);
    }

    private async Task RefreshAsync()
    {
        var profile = await _home.ProfileAsync(CancellationToken.None);
        _body.Children.Clear();
        _body.Children.Add(Ui.Heading(profile.Personal is { } p ? $"{p.GivenNames} {p.Surname}" : "Your profile"));
        _body.Children.Add(new Label { Text = $"Status: {Describe(profile.Status)}" });

        var details = new Button { Text = profile.Personal is null ? "Add personal details" : "Edit personal details" };
        details.Clicked += async (_, _) => await Navigation.PushAsync(new PersonalDetailsPage(_home, profile.Personal));
        _body.Children.Add(details);

        foreach (var document in profile.Documents)
        {
            _body.Children.Add(Ui.Card(
                new Label { Text = $"Passport {document.IssuingCountry} {document.NumberMasked}", FontAttributes = FontAttributes.Bold },
                Ui.Note($"Expires {document.ExpiresOn:d MMM yyyy} · {document.Status}"),
                Ui.Note($"Chip: {document.ChipStatus}")));
        }

        var passport = new Button { Text = profile.Documents.Count == 0 ? "Add passport" : "Add a new passport" };
        passport.Clicked += async (_, _) => await Navigation.PushAsync(new AddPassportPage(_home, _services.GetRequiredService<IMrzScanner>(), profile.Personal));
        _body.Children.Add(passport);

        if (profile.Personal is not null && profile.Documents.Count > 0)
        {
            var verify = new Button { Text = "Verify identity (passport chip and selfie)" };
            verify.Clicked += async (_, _) => await Navigation.PushAsync(new VerifyIdentityPage(_home, _services.GetRequiredService<IPassportChipReader>(), profile.Personal));
            _body.Children.Add(verify);
        }

        if (profile.Evidence.Count > 0)
        {
            _body.Children.Add(new Label { Text = "Checks", FontAttributes = FontAttributes.Bold });
            foreach (var group in profile.Evidence.GroupBy(e => e.Kind))
            {
                var latest = group.OrderByDescending(e => e.ObservedAt).First();
                _body.Children.Add(Ui.Note($"{latest.Kind}: {latest.Outcome}"));
            }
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
        var given = Ui.Field("Given names (as in the passport)", current?.GivenNames);
        var surname = Ui.Field("Surname (as in the passport)", current?.Surname);
        var birth = new DatePicker { Date = current?.DateOfBirth.ToDateTime(TimeOnly.MinValue) ?? new DateTime(1990, 1, 1), MaximumDate = DateTime.Today };
        var nationality = Ui.Field("Nationality (3 letters, e.g. JOR)", current?.Nationality);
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
            await home.SavePersonalAsync(new PersonalDetails(given.Text?.Trim() ?? string.Empty, surname.Text?.Trim() ?? string.Empty, DateOnly.FromDateTime(birth.Date ?? DateTime.Today), nationality.Text?.Trim().ToUpperInvariant() ?? string.Empty, visited.IsChecked, first.IsChecked), CancellationToken.None);
            await Navigation.PopAsync();
        });
        Content = Ui.Page(given, surname, new Label { Text = "Date of birth" }, birth, nationality, visitedRow, firstRow, save);
    }
}
