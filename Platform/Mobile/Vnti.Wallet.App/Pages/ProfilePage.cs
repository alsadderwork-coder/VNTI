using System.Globalization;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The traveller's profile, the same sections, fields and rules as the portal's (ADR-079), with one Save for the page.
/// Uploads by document type, other identity documents and the identity check act at once, as there.
/// </summary>
public sealed class ProfilePage : LivePage
{
    private readonly HomeApi _api;
    private readonly IPassportChipReader _reader;
    private readonly IIdentityCapture _capture;
    private readonly IMrzScanner _scanner;
    private readonly VerticalStackLayout _body = new() { Spacing = 14 };
    private ProfileView? _answer;

    public ProfilePage(HomeApi api, IPassportChipReader reader, IIdentityCapture capture, IMrzScanner scanner)
    {
        _api = api;
        _reader = reader;
        _capture = capture;
        _scanner = scanner;
        Title = L.T("nav.profile");
        Content = Ui.Page(_body);
    }

    protected override async Task LoadAsync()
    {
        var ct = CancellationToken.None;
        var profiles = _api.ProfileAsync(ct);
        var financial = _api.FinancialAsync(ct);
        var types = _api.DocumentTypesAsync(ct);
        var employers = _api.EmployerAsync(ct);
        var uploads = _api.AttachmentsAsync(ct);
        var catalogue = _api.CatalogueAsync(ct);
        var countries = _api.CountryProfilesAsync(ct);
        var submissions = _api.SubmissionsAsync(ct);
        var first = _api.FirstApprovalAsync(ct);
        var cards = _api.CardAsync(ct);
        await Task.WhenAll(profiles, financial, types, employers, uploads, catalogue, countries, submissions, first, cards);
        MemberDirectory.Take(await countries);

        var profile = await profiles;
        var employer = await employers;
        // ADR-063: the countries of the open application decide which document types are required.
        var chosen = (await submissions).FirstOrDefault(s => s.Open)?.Applications.Select(a => a.Destination).ToHashSet() ?? [];
        var needs = ApplicationRules.Documents([.. ApplicationRules.HomeAsking(await first), .. await catalogue], chosen, ApplicationRules.WithheldBy(await countries, AppSettings.HomeCountry));

        var personal = new PersonalSection(profile);
        var passport = new PassportSection(this, _api, _reader, _scanner, profile, personal, LoadAgainAsync, history: true);
        var names = new NamesSection(this, profile.Names ?? []);
        var contact = new ContactSection(profile, L.T("profile.contact.lead"));
        var work = new EmployerSection(employer, employer is not null, L.T("profile.employer.lead"));
        var funds = new FinancialSection(this, _api, await financial);
        var save = new Button { Text = L.T("profile.save") };
        save.Clicked += async (_, _) => await Ui.RunAsync(this, save, async () =>
        {
            if (!await FormField.CheckAsync([.. personal.Fields, .. passport.Fields, contact.Phone, .. work.Fields]))
            {
                return;
            }

            await personal.SaveAsync(_api);
            if (!await passport.SaveAsync())
            {
                return;
            }

            await contact.SaveAsync(_api);
            await _api.SaveNamesAsync(names.Names, CancellationToken.None);
            await funds.SaveAsync(_api);
            var informed = await work.SaveAsync(_api);
            await LoadAgainAsync();
            Ui.Toast(informed.Count == 0 ? L.T("profile.saved") : $"{L.T("profile.saved")} {L.T("profile.employer.informed", ("destinations", L.Join(informed.Select(Countries.Name))))}");
        });

        _body.Children.Clear();
        if (await cards is { Card: { } issued } card)
        {
            // ADR-096: the card first, as soon as there is one; a tap opens its page.
            var face = CardFace.Of(_api, card, issued).Tapped(() => Shell.Current.GoToAsync(AppShell.Card));
            SemanticProperties.SetHint(face, L.T("card.open"));
            _body.Children.Add(face);
        }

        IView[] sections =
        [
            Ui.TitleWithChip(L.T("profile.title"), L.Status(profile.Status), Ui.ToneOf(profile.Status)),
            Ui.Note(L.T("profile.lead")),
            passport,
            personal,
            new OtherDocumentsSection(this, _api, profile, await types, LoadAgainAsync),
            names,
            contact,
            work,
            Identity(profile),
            funds,
            new DocumentsSection(this, _api, needs, await uploads, L.T("profile.files.title"), L.T("profile.files.lead"), L.T("profile.files.none")),
            save,
            Ui.Card(SettingsPage.SignOut(this, _api)),
        ];
        foreach (var section in sections)
        {
            _body.Children.Add(section);
        }
    }

    private async Task CheckedAsync(ProfileView profile)
    {
        _answer = profile;
        try
        {
            await LoadAgainAsync();
        }
        finally
        {
            _answer = null;
        }
    }

    private Border Identity(ProfileView profile)
    {
        List<IView> rows = [Ui.SectionTitle(L.T("profile.identity.title")), Ui.Note(L.T("app.identity.lead")), .. IdentitySection.News(profile, _answer)];
        if (profile.Status == "Active" && _answer?.CheckPassed != false)
        {
            rows.Add(Ui.Notice(null, L.T("profile.identity.verified"), "Success"));
        }

        if (ApplicationRules.CanCheckIdentity(profile))
        {
            var check = new IdentitySection(this, _api, _reader, _capture, profile, CheckedAsync);
            // Verified already: a second check stays possible, but does not ask for attention.
            rows.Add(profile.Status == "Active" ? Ui.Opening(L.T("profile.identity.again"), check) : check);
        }

        if (profile.Photos is { Count: > 0 } photos)
        {
            rows.Add(Ui.SectionTitle(L.T("profile.photos.title")));
            var pictures = new HorizontalStackLayout { Spacing = 16 };
            foreach (var photo in photos)
            {
                pictures.Children.Add(Photo(photo.Kind));
            }

            rows.Add(pictures);
            rows.Add(Ui.Note(L.T("profile.photos.note")));
        }

        if (profile.Evidence.Count > 0)
        {
            var list = new VerticalStackLayout { Spacing = 10 };
            foreach (var e in profile.Evidence.OrderByDescending(e => e.ObservedAt))
            {
                var confidence = e.Confidence is { } value ? $" · {L.T("profile.evidence.confidence")}: {value.ToString(CultureInfo.InvariantCulture)}" : string.Empty;
                list.Children.Add(new VerticalStackLayout
                {
                    Spacing = 2,
                    Children = { Ui.TitleWithChip(L.Status(e.Kind), L.Status(e.Outcome), Ui.ToneOf(e.Outcome)), Ui.Note($"{e.Provider} · {L.DateTime(e.ObservedAt)}{confidence}") },
                });
            }

            rows.Add(Ui.Opening(L.T("profile.evidence.kind"), list));
        }

        return Ui.Card([.. rows]);
    }

    /// <summary>A photo the officers see (ADR-076), small on the page and large when tapped.</summary>
    private VerticalStackLayout Photo(string kind)
    {
        var name = L.T($"profile.photos.{kind}");
        var picture = new Image { WidthRequest = 112, HeightRequest = 149, Aspect = Aspect.AspectFill };
        SemanticProperties.SetDescription(picture, name);
        var open = new Button { Text = name, Style = Ui.Style("LinkButton") };
        SemanticProperties.SetDescription(open, L.T("ui.viewer.open", ("name", name)));
        Task OpenAsync() => Ui.RunAsync(this, open, async () => await ViewerPage.OpenAsync(this, name, "image/jpeg", await _api.PhotoAsync(kind, CancellationToken.None)));
        open.Clicked += async (_, _) => await OpenAsync();
        _ = ShowAsync();
        return new VerticalStackLayout { Children = { picture.Tapped(OpenAsync), open } };

        async Task ShowAsync()
        {
            try
            {
                var bytes = await _api.PhotoAsync(kind, CancellationToken.None, quiet: true);
                picture.Source = ImageSource.FromStream(() => new MemoryStream(bytes));
            }
            catch (Exception e) when (e is HttpRequestException or HomeException or TaskCanceledException)
            {
                // The button under it tries again and says what went wrong.
                picture.IsVisible = false;
            }
        }
    }
}
