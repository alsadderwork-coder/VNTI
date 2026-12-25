using Vnti.Wallet.Core;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// A verifier's request: who asks (the response URI's host, the only identity the redirect_uri prefix gives),
/// which credential answers, and which requested claims the traveller lets through. Nothing is sent until Share.
/// </summary>
public sealed class PresentPage : ContentPage
{
    private readonly WalletClient _wallet;
    private readonly Label _verifier = new() { FontAttributes = FontAttributes.Bold, FontSize = 18 };
    private readonly Picker _credential = new() { Title = L.T("trips.application") };
    private readonly VerticalStackLayout _claims = new() { Spacing = 6 };
    private readonly Dictionary<string, CheckBox> _choices = new(StringComparer.Ordinal);
    private PresentationPlan? _plan;

    public PresentPage(WalletClient wallet)
    {
        _wallet = wallet;
        Title = L.T("app.share.title");
        var share = new Button { Text = L.T("app.share.button") };
        var decline = new Button { Text = L.T("app.share.decline"), Style = Ui.Style("DangerButton") };
        share.Clicked += async (_, _) => await ShareAsync();
        decline.Clicked += async (_, _) => await DeclineAsync();
        _credential.SelectedIndexChanged += (_, _) => ShowClaims();
        var scroll = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 20,
                Spacing = 14,
                Children =
                {
                    new Label { Text = L.T("app.share.by") },
                    _verifier,
                    Ui.Notice(null, L.T("app.share.warning"), "Warning"),
                    _credential,
                    new Label { Text = L.T("app.share.what") },
                    _claims,
                    share,
                    decline,
                },
            },
        };
        Content = new Grid { Children = { scroll, Ui.Ribbon() } };
    }

    /// <summary>A claim in words, such as given_name; one this app does not know keeps its own name.</summary>
    internal static string NameOf(string claim) => L.Texts.Has($"app.claim.{claim}") ? L.T($"app.claim.{claim}") : claim.Replace('_', ' ');

    public void Load(PresentationPlan plan)
    {
        _plan = plan;
        _verifier.Text = new Uri(plan.Verifier).Host;
        _credential.ItemsSource = plan.Candidates.Select(c => $"{new Uri(c.Issuer).Host} · {L.Date(c.ReceivedAt)}").ToList();
        _credential.SelectedIndex = plan.Candidates.Count > 0 ? 0 : -1;
        ShowClaims();
    }

    private StoredCredential? Selected => _plan is { } plan && _credential.SelectedIndex >= 0 ? plan.Candidates[_credential.SelectedIndex] : null;

    private void ShowClaims()
    {
        _claims.Children.Clear();
        _choices.Clear();
        if (_plan is null || Selected is not { } credential)
        {
            _claims.Children.Add(new Label { Text = L.T("app.share.noMatch") });
            return;
        }

        foreach (var claim in _plan.Request.RequestedClaims.Where(credential.DisclosableClaims.Contains))
        {
            var box = new CheckBox { IsChecked = true };
            _choices[claim] = box;
            _claims.Children.Add(Ui.Tick(box, NameOf(claim)));
        }

        if (_choices.Count == 0)
        {
            _claims.Children.Add(new Label { Text = L.T("app.share.nothing") });
        }
    }

    private async Task ShareAsync()
    {
        if (_plan is null || Selected is not { } credential)
        {
            return;
        }

        try
        {
            await _wallet.PresentAsync(_plan, credential, _choices.Where(c => c.Value.IsChecked).Select(c => c.Key).ToList(), CancellationToken.None);
            await DisplayAlertAsync(L.T("app.share.done"), L.T("app.share.doneBody"), L.T("app.ok"));
            await Navigation.PopAsync();
        }
        catch (WalletException e)
        {
            await DisplayAlertAsync(L.T("app.notCompleted"), $"{e.Message} ({e.Code})", L.T("app.ok"));
        }
    }

    private async Task DeclineAsync()
    {
        if (_plan is not null)
        {
            try
            {
                await _wallet.DeclineAsync(_plan, CancellationToken.None);
            }
            catch (WalletException)
            {
                // The verifier's session may already have ended; declining locally is enough.
            }
        }

        await Navigation.PopAsync();
    }
}
