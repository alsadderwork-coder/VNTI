namespace Vnti.Wallet.App.Pages;

/// <summary>
/// O37: the answer to a destination's information request: the question, a file for each document asked for, the fields of
/// the form asked for, and a text. The destination checks the answer again; the limits here only save a refused upload.
/// </summary>
internal sealed class InformationReplyView : ContentView
{
    private const long MaxFileBytes = 5 * 1024 * 1024;
    private const long MaxTotalBytes = 10 * 1024 * 1024;
    private static readonly string[] Accepted = ["application/pdf", "image/jpeg", "image/png"];

    private readonly Page _page;
    private readonly Dictionary<string, PickedFile> _files = [];

    /// <param name="sent">After the answer went out; told whether the country had one already. When sending fails, everything typed stays.</param>
    public InformationReplyView(Page page, HomeApi home, DraftView draft, InformationRequestView request, Func<bool, Task> sent)
    {
        _page = page;
        var documents = request.Documents ?? [];
        var asksMore = documents.Count > 0 || request.Form is not null;
        var fileFields = documents.Select((d, i) => DocumentField($"rfi-{i + 1}", d)).ToList();
        var form = request.Form is { } asked ? AnswerFields.Of(asked) : null;
        var answer = new Editor { HeightRequest = 120, MaxLength = 4000 };
        var answerField = new FormField(L.T("applications.answer"), answer, required: !asksMore, () => asksMore ? null : L.Rules.Filled(answer.Text));
        var send = new Button { Text = L.T("applications.sendAnswer") };
        send.Clicked += async (_, _) => await Ui.RunAsync(page, send, async () =>
        {
            if (!await FormField.CheckAsync([.. fileFields, .. form?.Fields ?? [], answerField]))
            {
                return;
            }

            var text = answer.Text?.Trim();
            var files = _files.Select(f => new ReplyFile(f.Key, f.Value.Name, f.Value.MediaType, Convert.ToBase64String(f.Value.Content))).ToList();
            var already = false;
            try
            {
                await home.RespondAsync(draft.Id, request.Id, string.IsNullOrEmpty(text) ? null : text, form?.Answers, files.Count > 0 ? files : null, CancellationToken.None);
            }
            catch (HomeException e) when (e.Code == "already-answered")
            {
                already = true;
            }

            await sent(already);
        });
        List<IView> children =
        [
            Ui.SectionTitle(L.T("applications.asks")),
            new Label { Text = request.Question },
            Ui.Note(L.T("applications.respondBy", ("when", L.DateTime(request.RespondBy)))),
            .. fileFields,
        ];
        if (documents.Count > 0)
        {
            children.Add(Ui.Note(L.T("applications.replyFiles")));
        }

        if (form is not null)
        {
            children.Add(form);
        }

        Content = Ui.Card([.. children, answerField, send]);
    }

    /// <summary>ADR-092: the question and the answer that was sent, to read back.</summary>
    public static VerticalStackLayout Sent(InformationAnswerView answer)
    {
        List<IView> rows =
        [
            Ui.SectionTitle(L.T("applications.asks")),
            new Label { Text = answer.Question },
            Ui.SectionTitle(L.T("applications.answered.title")),
        ];
        if (answer.Response is { Length: > 0 } text)
        {
            rows.Add(new Label { Text = text });
        }

        rows.AddRange(answer.Answers.Select(a => Ui.Fact(a.Label, a.Value)));
        if (answer.Files.Count > 0)
        {
            rows.Add(Ui.Fact(L.T("applications.answered.files"), L.Join(answer.Files)));
        }

        rows.Add(Ui.Note(L.T("applications.answered.sent", ("when", L.DateTime(answer.SentAt)))));
        return Ui.Lines(rows);
    }

    private FormField DocumentField(string code, RequestedDocumentView document)
    {
        var state = Ui.Note(string.Empty);
        var choose = new Button { Text = L.T("app.file.add"), Style = Ui.Style("SecondaryButton") };
        var field = new FormField(document.Name, new VerticalStackLayout { Spacing = 4, Children = { state, choose } }, document.Required,
            () => !document.Required || _files.ContainsKey(code) ? null : L.T("app.rule.file"));
        choose.Clicked += async (_, _) => await Ui.RunAsync(_page, choose, async () =>
        {
            if (await PickedFiles.AskAsync(_page, document.Name, Accepted) is not { } file)
            {
                return;
            }

            var others = _files.Where(f => f.Key != code).Sum(f => (long)f.Value.Content.Length);
            if (!Accepted.Contains(file.MediaType) || file.Content.Length > MaxFileBytes || others + file.Content.Length > MaxTotalBytes)
            {
                field.Fail(L.T("applications.replyFiles"));
                return;
            }

            _files[code] = file;
            state.Text = file.Name;
            state.IsVisible = true;
            choose.Text = L.T("apply.docs.replace");
            field.Changed();
        });
        return field;
    }
}
