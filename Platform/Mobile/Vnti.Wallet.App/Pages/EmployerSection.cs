namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The employer, the same fields and rules as the portal (EmployerFields.svelte). The employment status comes first: an
/// employee names the employer and a role, the self-employed and an investor name the company, the others name none.
/// </summary>
internal sealed class EmployerSection : ContentView
{
    private static readonly string[] Statuses = ["employed", "selfEmployed", "investor", "unemployed", "retired", "student"];

    /// <summary>ISCO-08 major groups; the code is what is stored and sent.</summary>
    private static readonly string[] Roles = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "0"];

    private readonly bool _had;
    private readonly ChoiceBox _status;
    private readonly Entry _organisation;
    private readonly ChoiceBox _role;
    private readonly ChoiceBox _country;

    /// <param name="had">Whether the profile already holds an employer: then no status removes it.</param>
    public EmployerSection(EmployerDetails? employer, bool had, string lead, bool required = false)
    {
        _had = had;
        // Records saved before the status existed are an employee's.
        _status = new ChoiceBox([.. Statuses.Select(s => new Choice(s, L.T($"employment.{s}")))], employer is null ? null : employer.Status ?? "employed",
            L.T(required ? "profile.employer.statusPlaceholder" : "profile.employer.statusNone"), optional: !required);
        _organisation = new Entry { Text = employer?.Organisation, MaxLength = 200 };
        _role = new ChoiceBox([.. Roles.Select(r => new Choice(r, L.T($"occupation.{r}")))], employer?.Role, L.T("profile.employer.rolePlaceholder"), optional: true);
        _country = new ChoiceBox(Countries.World(), employer?.Country);
        var status = FormField.Choice(L.T("profile.employer.status"), _status, required, empty: L.T("profile.employer.statusPlaceholder"));
        var company = new VerticalStackLayout { Spacing = 12 };
        void Follow()
        {
            company.Children.Clear();
            Fields = [status];
            if (!NamesCompany)
            {
                return;
            }

            var employed = _status.Value == "employed";
            FormField[] fields =
            [
                FormField.Text(L.T(employed ? "profile.employer.organisation" : "profile.employer.company"), Detached(_organisation), required: true),
                FormField.Choice(employed ? L.T("profile.employer.role") : $"{L.T("profile.employer.role")} {L.T("apply.optional")}", Detached(_role), employed, empty: L.T("profile.employer.roleRequired")),
                FormField.Choice(L.T("profile.employer.country"), Detached(_country)),
            ];
            foreach (var field in fields)
            {
                company.Children.Add(field);
            }

            Fields = [status, .. fields];
        }

        _status.Changed += (_, _) => Follow();
        Follow();
        Content = Ui.Card(Ui.SectionTitle(L.T("profile.employer.title")), Ui.Note(lead), status, company);
    }

    public IReadOnlyList<FormField> Fields { get; private set; } = [];

    /// <summary>The fields as typed, complete or not; null without a status.</summary>
    public EmployerDetails? Typed => _status.Value switch
    {
        null => null,
        _ when NamesCompany => new EmployerDetails(_organisation.Text?.Trim() ?? string.Empty, _role.Value ?? string.Empty, _country.Value ?? string.Empty, Status: _status.Value),
        var other => new EmployerDetails(string.Empty, string.Empty, string.Empty, Status: other),
    };

    public bool IsComplete => Typed switch
    {
        null => false,
        _ when !NamesCompany => true,
        var e => e.Organisation.Length > 0 && e.Country.Length > 0 && (e.Status != "employed" || e.Role.Length > 0),
    };

    private bool NamesCompany => _status.Value is "employed" or "selfEmployed" or "investor";

    /// <summary>Saves or removes the employer; returns the countries that held it and were told.</summary>
    public async Task<IReadOnlyList<string>> SaveAsync(HomeApi api) =>
        Typed is null && !_had ? [] : await api.SaveEmployerAsync(Typed, CancellationToken.None);

    /// <summary>An input moves into a new field with its label; it leaves the earlier one first.</summary>
    private static T Detached<T>(T input)
        where T : View
    {
        (input.Parent as Layout)?.Children.Remove(input);
        return input;
    }
}
