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
        await Task.WhenAll(profiles, financial, types, employers, uploads, catalogue, countries, submissions, first);
        MemberDirectory.Take(await countries);

        var profile = await profiles;
        var employer = await employers;
        // ADR-063: the countries of the open application decide which document types are required.
        var chosen = (await submissions).FirstOrDefault(s => s.Open)?.Applications.Select(a => a.Destination).ToHashSet() ?? [];
        var needs = ApplicationRules.Documents([.. ApplicationRules.HomeAsking(await first), .. await catalogue], chosen, ApplicationRules.WithheldBy(await countries, AppSettings.HomeCountry));

        var personal = new PersonalSection(profile);
        var passport = new PassportSection(this, _api, _scanner, profile, personal, LoadAgainAsync, history: true);
        var names = new NamesSection(this, profile.Names ?? []);
        var contact = new ContactSection(profile);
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
            await passport.SaveAsync();
            await contact.SaveAsync(_api);
            await _api.SaveNamesAsync(names.Names, CancellationToken.None);
            await funds.SaveAsync(_api);
            var informed = await work.SaveAsync(_api);
            await LoadAgainAsync();
            Ui.Toast(informed.Count == 0 ? L.T("profile.saved") : $"{L.T("profile.saved")} {L.T("profile.employer.informed", ("destinations", L.Join(informed.Select(Countries.Name))))}");
        });

        _body.Children.Clear();
        IView[] sections =
        [
            Ui.TitleWithChip(L.T("profile.title"), L.Status(profile.Status), Ui.ToneOf(profile.Status)),
            Ui.Note(L.T("profile.lead")),
            personal,
            passport,
            new OtherDocumentsSection(this, _api, profile, await types, LoadAgainAsync),
            names,
            contact,
            work,
            Identity(profile),
            funds,
            new DocumentsSection(this, _api, needs, await uploads, L.T("profile.files.title"), L.T("profile.files.lead"), L.T("profile.files.none")),
            save,
        ];
        foreach (var section in sections)
        {
            _body.Children.Add(section);
        }
    }

    private Border Identity(ProfileView profile)
    {
        List<IView> rows = [Ui.SectionTitle(L.T("profile.identity.title")), Ui.Note(L.T("app.identity.lead")), .. IdentitySection.News(profile)];
        if (profile.Status == "Active")
        {
            rows.Add(Ui.Notice(null, L.T("profile.identity.verified"), "Success"));
        }

        if (IdentitySection.CanVerify(profile))
        {
            var check = new IdentitySection(this, _api, _reader, _capture, profile, LoadAgainAsync);
            // Verified already: a second check stays possible, but does not ask for attention.
            rows.Add(profile.Status == "Active" ? Ui.Opening(L.T("app.identity.again"), check) : check);
        }

        if (profile.Photos is { Count: > 0 } photos)
        {
            rows.Add(Ui.Fact(L.T("profile.photos.title"), L.Join(photos.Select(p => L.T($"profile.photos.{p.Kind}")))));
            var buttons = new VerticalStackLayout { Spacing = 4 };
            foreach (var photo in photos)
            {
                var name = L.T($"profile.photos.{photo.Kind}");
                var view = new Button { Text = L.T("ui.viewer.open", ("name", name)), Style = Ui.Style("SecondaryButton") };
                view.Clicked += async (_, _) => await Ui.RunAsync(this, view, async () => await ViewerPage.OpenAsync(this, name, "image/jpeg", await _api.PhotoAsync(photo.Kind, CancellationToken.None)));
                buttons.Children.Add(view);
            }

            rows.Add(buttons);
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
}
