namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The personal details, the same fields and rules as the portal (PersonalCard.svelte): the nationality is the one of the
/// account, and a citizen of a country that is not a member may declare a residence permit (ADR-061).
/// </summary>
internal sealed class PersonalSection : ContentView
{
    private readonly Entry _given;
    private readonly Entry _surname;
    private readonly DateBox _birth;
    private readonly ChoiceBox _nationality;
    private readonly CheckBox _resident;
    private readonly Entry _permit = new() { MaxLength = 30, FlowDirection = FlowDirection.LeftToRight };

    public PersonalSection(ProfileView profile)
    {
        var home = Countries.Name(AppSettings.HomeCountry);
        var members = MemberDirectory.Current;
        var own = members.FirstOrDefault(m => m.Country == AppSettings.HomeCountry)?.Nationality;
        _given = new Entry { Text = profile.Personal?.GivenNames, ReturnType = ReturnType.Next };
        _surname = new Entry { Text = profile.Personal?.Surname, ReturnType = ReturnType.Next };
        _birth = new DateBox(profile.Personal?.DateOfBirth, new DateOnly(1900, 1, 1), DateOnly.FromDateTime(DateTime.Today));
        // A member's citizen holds the profile with their own country, so other members' nationalities are not offered.
        _nationality = profile.RegisteredNationality is { } registered
            ? new ChoiceBox([new Choice(registered, Countries.Name(registered))], registered) { Locked = true }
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
        Fields =
        [
            FormField.Text(L.T("field.givenNames"), _given, required: true),
            FormField.Text(L.T("field.surname"), _surname, required: true),
            FormField.Date(L.T("field.dateOfBirth"), _birth),
            FormField.Choice(L.T("app.nationality"), _nationality, hint: _nationality.Locked ? L.T("profile.personal.nationalityLocked") : null),
            new FormField(null, residence, required: false, () => residence.IsVisible && _resident.IsChecked ? L.Rules.PermitNumber(_permit.Text) : null),
        ];
        List<IView> children = [Ui.SectionTitle(L.T("profile.personal.title")), Ui.Note(L.T("profile.personal.lead")), .. Fields];
        if (profile.Residence is { } confirmed)
        {
            children.Add(Ui.Notice(L.T("profile.personal.residenceTitle"), L.T("profile.personal.residenceBody", ("number", confirmed.PermitNumberMasked), ("date", L.Date(confirmed.ValidUntil))), "Success"));
        }

        Content = Ui.Card([.. children]);
    }

    public IReadOnlyList<FormField> Fields { get; }

    public DateOnly? DateOfBirth => _birth.Value;

    public string? Nationality => _nationality.Value;

    /// <summary>
    /// Saves the details. Once the identity is verified the home service refuses them, so they are sent only when one
    /// changed; the rest of the page can then still be saved.
    /// </summary>
    public async Task SaveAsync(HomeApi api)
    {
        var profile = await api.ProfileAsync(CancellationToken.None);
        var before = ApplicationRules.BeforeIdentityCheck(profile);
        var details = new PersonalInput(_given.Text.Trim(), _surname.Text.Trim(), _birth.Value!.Value, _nationality.Value!, before && _resident.IsChecked && _permit.Text?.Trim() is { Length: > 0 } number ? number.ToUpperInvariant() : null);
        var unchanged = profile.Personal is { } now && Same(details.GivenNames, now.GivenNames) && Same(details.Surname, now.Surname) && details.DateOfBirth == now.DateOfBirth && details.Nationality == now.Nationality;
        if (before || !unchanged)
        {
            await api.SavePersonalAsync(details, CancellationToken.None);
        }
    }

    private static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
}
