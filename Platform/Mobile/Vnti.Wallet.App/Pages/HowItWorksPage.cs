namespace Vnti.Wallet.App.Pages;

/// <summary>
/// What VNTI is and the four steps, open to everyone. What the operator publishes (ADR-073) takes the place of the
/// built-in words, as on the portal's home page; without a connection the built-in words stay.
/// </summary>
public sealed class HowItWorksPage : ContentPage
{
    private static readonly string[] Steps = ["nationality", "profile", "apply", "decide"];
    private static readonly string[] Control = ["p1", "p2", "p3"];

    private readonly HomeApi _api;
    private bool _loaded;

    public HowItWorksPage(HomeApi api)
    {
        _api = api;
        Title = L.T("home.how");
        Show(null);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_loaded)
        {
            return;
        }

        try
        {
            Show((await _api.SharedContentAsync(CancellationToken.None))?.Content);
            _loaded = true;
        }
        catch (Exception e) when (e is HttpRequestException or HomeException or TaskCanceledException or System.Text.Json.JsonException)
        {
            // The page is complete with the built-in words.
        }
    }

    private void Show(SharedContent? shared)
    {
        List<IView> children =
        [
            .. Notices(shared),
            Ui.Hero(Or(shared?.Hero?.Title, "home.title"), L.T("home.eyebrow"), Or(shared?.Hero?.Subtitle, "home.lead")),
            Ui.SectionTitle(L.T("home.how")),
        ];
        List<(string Title, string Text)> steps = [.. (shared?.Steps ?? []).Select(s => (L.Pick(s.Title), L.Pick(s.Text))).Where(s => s.Item1.Length > 0)];
        if (steps.Count == 0)
        {
            steps = [.. Steps.Select(s => (L.T($"home.how.{s}"), L.T($"home.how.{s}.text")))];
        }

        children.AddRange(steps.Select((s, i) => Ui.Card(new Label { Text = $"{i + 1}. {s.Title}", FontAttributes = FontAttributes.Bold, FontSize = 16 }, Ui.Note(s.Text))));
        List<View> questions = [.. (shared?.Questions ?? []).Select(q => (Q: L.Pick(q.Question), A: L.Pick(q.Answer))).Where(q => q.Q.Length > 0 && q.A.Length > 0).Select(q => Ui.Opening(q.Q, new Label { Text = q.A }))];
        if (questions.Count > 0)
        {
            children.Add(Ui.Card([Ui.SectionTitle(L.T("home.faq")), .. questions]));
        }

        children.Add(Ui.Card(
        [
            Ui.SectionTitle(L.T("home.control")),
            Ui.Note(L.T("home.control.text")),
            .. Control.Select(p => new Label { Text = $"• {L.T($"home.control.{p}")}" }),
        ]));
        children.Add(Ui.Link(L.T("home.services"), () => Navigation.PushAsync(new ServicesPage(_api))));
        Content = Ui.Page([.. children]);
    }

    /// <summary>What the operator wants every traveller to know now (FR-OPS-049), also above the first screen.</summary>
    internal static IEnumerable<Border> Notices(SharedContent? shared) => (shared?.Notices ?? [])
        .Select(n => (Title: L.Pick(n.Title), Text: L.Pick(n.Text), n.Level)).Where(n => n.Title.Length > 0)
        .Select(n => Ui.Notice(n.Title, n.Text, n.Level == "warning" ? "Warning" : "Chip"));

    private static string Or(Dictionary<string, string>? published, string key) => L.Pick(published) is { Length: > 0 } text ? text : L.T(key);
}
