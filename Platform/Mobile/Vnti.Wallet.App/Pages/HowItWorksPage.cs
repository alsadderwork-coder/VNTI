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

    public HowItWorksPage(HomeApi api)
    {
        _api = api;
        Title = L.T("home.how");
        Show();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (await LandingContent.RefreshAsync(_api))
        {
            Show();
        }
    }

    private void Show()
    {
        var shared = LandingContent.Current;
        Content = Ui.Page(
        [
            .. Notices(shared),
            Ui.Hero(Headline(shared), L.T("home.eyebrow"), Lead(shared)),
            .. Sections(shared, Ui.SectionTitle),
            Ui.Link(L.T("home.services"), () => Navigation.PushAsync(new ServicesPage(_api))),
        ]);
    }

    internal static string Headline(SharedContent? shared) => Or(shared?.Hero?.Title, "home.title");

    internal static string Lead(SharedContent? shared) => Or(shared?.Hero?.Subtitle, "home.lead");

    /// <summary>The steps, the questions and the traveller's control of the data, in the portal's order; also under the first screen.</summary>
    internal static IEnumerable<IView> Sections(SharedContent? shared, Func<string, Label> heading)
    {
        yield return heading(L.T("home.how"));
        List<(string Title, string Text)> steps = [.. (shared?.Steps ?? []).Select(s => (L.Pick(s.Title), L.Pick(s.Text))).Where(s => s.Item1.Length > 0)];
        if (steps.Count == 0)
        {
            steps = [.. Steps.Select(s => (L.T($"home.how.{s}"), L.T($"home.how.{s}.text")))];
        }

        foreach (var (step, i) in steps.Select((s, i) => (s, i)))
        {
            yield return Ui.Card(new Label { Text = $"{i + 1}. {step.Title}", FontAttributes = FontAttributes.Bold, FontSize = 16 }, Ui.Note(step.Text));
        }

        List<View> questions = [.. (shared?.Questions ?? []).Select(q => (Q: L.Pick(q.Question), A: L.Pick(q.Answer))).Where(q => q.Q.Length > 0 && q.A.Length > 0).Select(q => Ui.Opening(q.Q, new Label { Text = q.A }))];
        if (questions.Count > 0)
        {
            yield return Ui.Card([Ui.SectionTitle(L.T("home.faq")), .. questions]);
        }

        yield return Ui.Card(
        [
            Ui.SectionTitle(L.T("home.control")),
            Ui.Note(L.T("home.control.text")),
            .. Control.Select(p => new Label { Text = $"• {L.T($"home.control.{p}")}" }),
        ]);
    }

    /// <summary>What the operator wants every traveller to know now (FR-OPS-049), also above the first screen.</summary>
    internal static IEnumerable<Border> Notices(SharedContent? shared) => (shared?.Notices ?? [])
        .Select(n => (Title: L.Pick(n.Title), Text: L.Pick(n.Text), n.Level)).Where(n => n.Title.Length > 0)
        .Select(n => Ui.Notice(n.Title, n.Text, n.Level == "warning" ? "Warning" : "Chip"));

    private static string Or(Dictionary<string, string>? published, string key) => L.Pick(published) is { Length: > 0 } text ? text : L.T(key);
}
