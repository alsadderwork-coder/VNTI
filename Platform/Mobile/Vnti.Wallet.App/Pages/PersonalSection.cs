using Vnti.Mrtd;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The personal details, the same fields and rules as the portal (PersonalCard.svelte): the name in one field as the
/// passport shows it (ADR-083), the nationality of the account, and for a citizen of a country that is not a member a
/// residence permit (ADR-061). What the passport chip said is shown and cannot be changed here.
/// </summary>
internal sealed class PersonalSection : ContentView
{
    private readonly Entry _name;
    private readonly DateBox _birth;
    private readonly ChoiceBox _nationality;
    private readonly CheckBox _resident;
    private readonly Entry _permit = new() { MaxLength = 30, FlowDirection = FlowDirection.LeftToRight };
    private readonly IReadOnlyList<FormField> _fields;

    public PersonalSection(ProfileView profile)
    {
        var home = Countries.Name(AppSettings.HomeCountry);
        var members = MemberDirectory.Current;
        var own = members.FirstOrDefault(m => m.Country == AppSettings.HomeCountry)?.Nationality;
        var passport = ApplicationRules.Passport(profile);
        var read = profile.Personal is not null && passport is { ChipRead: true };
        _name = new Entry { Text = profile.Personal?.Name ?? profile.RegisteredName, IsReadOnly = read && !passport!.NameShortened, IsTextPredictionEnabled = false, IsSpellCheckEnabled = false };
        _birth = new DateBox(profile.Personal?.DateOfBirth, new DateOnly(1900, 1, 1), DateOnly.FromDateTime(DateTime.Today)) { IsEnabled = !read };
        // A member's citizen holds the profile with their own country, so other members' nationalities are not offered.
        _nationality = (profile.RegisteredNationality ?? (read ? profile.Personal!.Nationality : null)) is { } known
            ? new ChoiceBox([new Choice(known, Countries.Name(known))], known) { Locked = true }
            : new ChoiceBox(Countries.World(members.Select(m => m.Nationality).Where(n => n != own).ToHashSet()), profile.Personal?.Nationality);
        _resident = new CheckBox { IsChecked = profile.VettingBasis == "resident" };
        var permit = FormField.Text(L.T("profile.personal.permitNumber"), _permit, L.Rules.PermitNumber, hint: L.T("profile.personal.permitHint", ("country", home)));
        var partly = Ui.Note(L.T("profile.personal.notResidentHint", ("country", home)));
        var residence = new VerticalStackLayout { Spacing = 8, Children = { Ui.Tick(_resident, L.T("profile.personal.residentCheck", ("country", home))), permit, partly } };
        // Verified details change only through a new verification, so the permit is not asked again.
        void Follow()
        {
            residence.IsVisible = ApplicationRules.BeforeIdentityCheck(profile) && _nationality.Value is { } n && n != own;
            permit.IsVisible = _resident.IsChecked;
            partly.IsVisible = !_resident.IsChecked;
        }

        _nationality.Changed += (_, _) => Follow();
        _resident.CheckedChanged += (_, _) => Follow();
        Follow();
        _fields =
        [
            FormField.Text(L.T("field.passportName"), _name, required: true, hint: L.T(!read ? "field.passportNameHint" : passport!.NameShortened ? "app.passport.nameShortened" : "app.passport.fromChip")),
            FormField.Date(L.T("field.dateOfBirth"), _birth),
            FormField.Choice(L.T("app.nationality"), _nationality, hint: profile.RegisteredNationality is not null ? L.T("profile.personal.nationalityLocked") : null),
            new FormField(null, residence, required: false, () => residence.IsVisible && _resident.IsChecked ? L.Rules.PermitNumber(_permit.Text) : null),
        ];
        List<IView> children = [Ui.SectionTitle(L.T("profile.personal.title")), Ui.Note(L.T("profile.personal.lead")), .. _fields];
        if (profile.Residence is { } confirmed)
        {
            children.Add(Ui.Notice(L.T("profile.personal.residenceTitle"), L.T("profile.personal.residenceBody", ("number", confirmed.PermitNumberMasked), ("date", L.Date(confirmed.ValidUntil))), "Success"));
        }

        Content = Ui.Card([.. children]);
    }

    /// <summary>The fields to check; none while the passport step still has to say them.</summary>
    public IReadOnlyList<FormField> Fields => IsVisible ? _fields : [];

    public DateOnly? DateOfBirth => _birth.Value;

    public string? Nationality => _nationality.Value;

    /// <summary>What the printed lines of the passport say, where nothing was typed yet.</summary>
    public void Fill(MrzData mrz)
    {
        if (string.IsNullOrWhiteSpace(_name.Text))
        {
            _name.Text = $"{mrz.GivenNames} {mrz.Surname}".Trim();
        }

        if (_birth.Value is null)
        {
            _birth.Set(mrz.DateOfBirth);
        }
    }

    /// <summary>
    /// Saves the details. Once the identity is verified the home service refuses them, so they are sent only when one
    /// changed; the rest of the page can then still be saved.
    /// </summary>
    public async Task SaveAsync(HomeApi api)
    {
        if (!IsVisible)
        {
            return;
        }

        var profile = await api.ProfileAsync(CancellationToken.None);
        var before = ApplicationRules.BeforeIdentityCheck(profile);
        var details = new PersonalInput(_name.Text.Trim(), _birth.Value!.Value, _nationality.Value!, before && _resident.IsChecked && _permit.Text?.Trim() is { Length: > 0 } number ? number.ToUpperInvariant() : null);
        var unchanged = profile.Personal is { } now && string.Equals(details.FullName, now.Name, StringComparison.OrdinalIgnoreCase) && details.DateOfBirth == now.DateOfBirth && details.Nationality == now.Nationality;
        if (before || !unchanged)
        {
            await api.SavePersonalAsync(details, CancellationToken.None);
        }
    }
}
