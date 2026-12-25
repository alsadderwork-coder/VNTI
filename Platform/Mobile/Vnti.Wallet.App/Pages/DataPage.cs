namespace Vnti.Wallet.App.Pages;

/// <summary>Your data (BR-PRF-23: never blocked): a copy of it, who received it, and requests to correct, restrict or delete it.</summary>
public sealed class DataPage : LivePage
{
    private const int LongestReason = 2000;
    private static readonly string[] Kinds = ["Correction", "Restriction", "Deletion"];
    private readonly HomeApi _api;

    public DataPage(HomeApi api)
    {
        _api = api;
        Title = L.T("nav.data");
    }

    protected override async Task LoadAsync()
    {
        var requests = _api.DataRequestsAsync(CancellationToken.None);
        var profile = _api.ProfileAsync(CancellationToken.None);
        var disclosures = _api.DisclosuresAsync(CancellationToken.None);
        await Task.WhenAll(requests, profile, disclosures);
        List<IView> children = [Ui.Heading(L.T("data.title")), Ui.Note(L.T("data.lead")), Download(), Log(await disclosures), Request((await profile).Personal)];
        if (await requests is { Count: > 0 } sent)
        {
            children.Add(Ui.Card([Ui.SectionTitle(L.T("data.requests.title")), .. sent.Select(Line)]));
        }

        Content = Pulled([.. children]);
    }

    private Border Download()
    {
        var button = new Button { Text = L.T("data.download.button"), Style = Ui.Style("SecondaryButton") };
        button.Clicked += async (_, _) => await Ui.RunAsync(this, button, async () =>
        {
            var content = await _api.ExportAsync(CancellationToken.None);
            await File.WriteAllBytesAsync(HomeApi.ExportFile, content);
            await Share.Default.RequestAsync(new ShareFileRequest(L.T("data.download.title"), new ShareFile(HomeApi.ExportFile, "application/json")));
        });
        return Ui.Card(Ui.SectionTitle(L.T("data.download.title")), Ui.Note(L.T("data.download.lead")), button);
    }

    private static Border Log(IReadOnlyList<DisclosureView> disclosures)
    {
        List<IView> rows = [Ui.SectionTitle(L.T("data.log.title")), Ui.Note(L.T("data.log.lead"))];
        if (disclosures.Count == 0)
        {
            rows.Add(Ui.Note(L.T("data.log.none")));
        }

        foreach (var d in disclosures)
        {
            var why = d.RecipientKind switch
            {
                "Destination" => d.Note is { } note ? $"{L.T("data.log.consent")} · {note}" : L.T("data.log.consent"),
                "Country" => $"{d.LegalBasis} · {L.T("data.log.releasedBy", ("destination", Countries.Name(d.Destination)))}",
                _ => L.T("data.log.via", ("destination", Countries.Name(d.Destination))),
            };
            rows.Add(new BoxView { HeightRequest = 1 }.Themed(BoxView.ColorProperty, "Outline"));
            rows.Add(Ui.TitleWithChip(Countries.Name(d.Recipient), L.T($"data.log.kind.{d.RecipientKind}"), "Chip"));
            rows.Add(Ui.Note(L.DateTime(d.At)));
            rows.Add(new Label { Text = d.Purpose, FontSize = 14 });
            rows.Add(Ui.Note(why));
            rows.Add(Ui.Note($"{L.T("data.log.fields")}: {string.Join(", ", d.Fields)}"));
        }

        return Ui.Card([.. rows]);
    }

    private Border Request(PersonalDetails? personal)
    {
        var kind = new ChoiceBox([.. Kinds.Select(k => new Choice(k, L.T($"data.request.{k}")))], Kinds[0]);
        var given = new Entry { Text = personal?.GivenNames };
        var surname = new Entry { Text = personal?.Surname };
        var birth = new DateBox(personal?.DateOfBirth, new DateOnly(1900, 1, 1), DateOnly.FromDateTime(DateTime.Today));
        var nationality = new ChoiceBox(Countries.World(), personal?.Nationality);
        FormField[] proposed =
        [
            FormField.Text(L.T("field.givenNames"), given, required: true),
            FormField.Text(L.T("field.surname"), surname, required: true),
            FormField.Date(L.T("field.dateOfBirth"), birth),
            FormField.Choice(L.T("app.nationality"), nationality),
        ];
        var corrections = new VerticalStackLayout { Spacing = 12 };
        foreach (var field in proposed)
        {
            corrections.Children.Add(field);
        }

        var deletion = Ui.Notice(null, L.T("data.request.deletionNote"), "Warning");
        deletion.IsVisible = false;
        kind.Changed += (_, _) =>
        {
            corrections.IsVisible = kind.Value == "Correction";
            deletion.IsVisible = kind.Value == "Deletion";
        };
        var reason = new Editor { HeightRequest = 100, MaxLength = LongestReason };
        var reasonField = new FormField(L.T("field.reason"), reason, required: true, () => L.Rules.Filled(reason.Text));
        var send = new Button { Text = L.T("data.request.send") };
        send.Clicked += async (_, _) => await Ui.RunAsync(this, send, async () =>
        {
            var correcting = kind.Value == "Correction";
            if (!await FormField.CheckAsync([.. correcting ? proposed : [], reasonField]))
            {
                return;
            }

            var corrected = correcting ? new PersonalDetails(given.Text!.Trim(), surname.Text!.Trim(), birth.Value!.Value, nationality.Value!) : null;
            await _api.RequestDataAsync(kind.Value!, reason.Text.Trim(), corrected, CancellationToken.None);
            Ui.Toast(L.T("data.request.sent"));
            await LoadAgainAsync();
        });
        return Ui.Card(Ui.SectionTitle(L.T("data.request.title")), Ui.Note(L.T("data.request.lead")), FormField.Choice(L.T("data.request.kind"), kind), corrections, deletion, reasonField, send);
    }

    private static VerticalStackLayout Line(DataRequestView r)
    {
        var tone = r.Status switch { "Approved" => "Success", "Rejected" => "Danger", _ => "Chip" };
        return new VerticalStackLayout
        {
            Spacing = 3,
            Children =
            {
                Ui.TitleWithChip(L.T($"data.request.{r.Kind}"), L.Status(r.Status), tone),
                Ui.Note(L.T("data.requests.sent", ("when", L.DateTime(r.CreatedAt)))),
                new Label { Text = r.Reason, FontSize = 14 },
                Ui.Note(r.Proposed is { } p ? $"{L.T("data.requests.proposed")} {p.GivenNames} {p.Surname}, {L.Date(p.DateOfBirth)}, {Countries.Name(p.Nationality)}" : string.Empty),
                Ui.Note(r.DecisionNote is { } note ? $"{L.T("data.requests.decision")} {note}" : string.Empty),
                Ui.Note(r.ErasureDueAt is { } due ? L.T("data.requests.erasure", ("when", L.Date(due))) : string.Empty),
            },
        };
    }
}
