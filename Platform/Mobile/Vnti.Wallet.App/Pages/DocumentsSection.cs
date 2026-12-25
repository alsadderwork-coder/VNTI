namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The documents of the profile, collected once by type and sent at once, as on the portal (ProfileDocuments.svelte). The
/// traveller sees only that a document is required, not which country asks (Ahmad, 23 December 2026).
/// </summary>
internal sealed class DocumentsSection : ContentView
{
    private readonly Page _page;
    private readonly HomeApi _api;
    private readonly List<AttachmentView> _uploads;
    private readonly VerticalStackLayout _rows = new() { Spacing = 14 };
    private readonly IReadOnlyList<DocumentNeed> _needs;

    public DocumentsSection(Page page, HomeApi api, IReadOnlyList<DocumentNeed> needs, IEnumerable<AttachmentView> uploads, string title, string lead, string none)
    {
        _page = page;
        _api = api;
        _needs = needs;
        _uploads = [.. uploads.Where(u => u.Destination == "*")];
        foreach (var need in needs)
        {
            _rows.Children.Add(Row(need));
        }

        Content = needs.Count == 0
            ? Ui.Card(Ui.SectionTitle(title), Ui.Note(none))
            : Ui.Card(Ui.SectionTitle(title), Ui.Note(lead), _rows, Ui.Note(L.T("profile.docs.privacy")));
    }

    /// <summary>A document was added or removed.</summary>
    public event EventHandler? Changed;

    /// <summary>The required documents that are not there yet, by their names.</summary>
    public IReadOnlyList<string> Missing => [.. _needs.Where(n => n.Required && Held(n) is null).Select(NameOf)];

    internal static string NameOf(DocumentNeed need) => RichContent.Text(need.Requirement.Label, need.DefaultLanguage, need.Code);

    private AttachmentView? Held(DocumentNeed need) => _uploads.FirstOrDefault(u => u.RequirementCode == need.Code);

    private VerticalStackLayout Row(DocumentNeed need)
    {
        var name = NameOf(need);
        var held = Held(need);
        var row = new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                Ui.TitleWithChip(name, L.T(need.Required ? "svc.required" : "svc.optional"), need.Required ? "Warning" : "Chip"),
                Ui.Note(RichContent.Text(need.Requirement.Hint, need.DefaultLanguage)),
                Ui.Note(ServiceDetailPage.FileRule(need.MediaTypes, need.MaxSizeKb)),
            },
        };
        var error = new Label { FontSize = 13, IsVisible = false }.Themed(Label.TextColorProperty, "Danger");
        var choose = new Button { Text = L.T(held is null ? "app.file.add" : "apply.docs.replace"), Style = Ui.Style("SecondaryButton") };
        choose.Clicked += async (_, _) => await Ui.RunAsync(_page, choose, async () =>
        {
            error.IsVisible = false;
            if (await PickedFiles.AskAsync(_page, name, need.MediaTypes) is not { } file)
            {
                return;
            }

            var problem = !need.MediaTypes.Contains(file.MediaType) ? L.T("apply.docs.wrongType", ("types", PickedFiles.Names(need.MediaTypes)))
                : file.Content.Length > need.MaxSizeKb * 1024L ? L.T("apply.docs.tooBig", ("size", need.MaxSizeKb))
                : null;
            if (problem is not null)
            {
                error.Text = problem;
                error.IsVisible = true;
                SemanticScreenReader.Announce(problem);
                return;
            }

            var saved = await _api.UploadToProfileAsync(need.Code, file, CancellationToken.None);
            _uploads.RemoveAll(u => u.RequirementCode == need.Code);
            _uploads.Add(saved);
            Redraw(row, need);
            Ui.Toast(L.T("apply.docs.uploaded", ("name", file.Name)));
        });
        if (held is not null)
        {
            row.Children.Add(new Label { Text = held.FileName, FontSize = 14, LineBreakMode = LineBreakMode.MiddleTruncation });
        }

        row.Children.Add(error);
        row.Children.Add(choose);
        if (held is not null)
        {
            var view = new Button { Text = L.T("ui.viewer.view"), Style = Ui.Style("LinkButton") };
            SemanticProperties.SetDescription(view, L.T("ui.viewer.open", ("name", held.FileName)));
            view.Clicked += async (_, _) => await Ui.RunAsync(_page, view, async () =>
                await ViewerPage.OpenAsync(_page, held.FileName, held.MediaType, await _api.AttachmentContentAsync(held.Id, CancellationToken.None)));
            var remove = new Button { Text = L.T("profile.files.delete"), Style = Ui.Style("DangerButton") };
            SemanticProperties.SetDescription(remove, $"{L.T("apply.docs.remove")}: {held.FileName}");
            remove.Clicked += async (_, _) => await Ui.RunAsync(_page, remove, async () =>
            {
                await _api.DeleteAttachmentAsync(held.Id, CancellationToken.None);
                _uploads.Remove(held);
                Redraw(row, need);
            });
            row.Children.Add(new HorizontalStackLayout { Spacing = 8, Children = { view, remove } });
        }

        return row;
    }

    private void Redraw(VerticalStackLayout row, DocumentNeed need)
    {
        var at = _rows.Children.IndexOf(row);
        _rows.Children[at] = Row(need);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
