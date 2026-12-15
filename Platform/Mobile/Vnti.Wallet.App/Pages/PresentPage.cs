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
    private readonly Picker _credential = new() { Title = "Authorisation" };
    private readonly VerticalStackLayout _claims = new() { Spacing = 6 };
    private readonly Dictionary<string, CheckBox> _choices = new(StringComparer.Ordinal);
    private PresentationPlan? _plan;

    public PresentPage(WalletClient wallet)
    {
        _wallet = wallet;
        Title = "Share authorisation";
        var share = new Button { Text = "Share" };
        var decline = new Button { Text = "Decline", BackgroundColor = Colors.Transparent, TextColor = Colors.DarkRed };
        share.Clicked += async (_, _) => await ShareAsync();
        decline.Clicked += async (_, _) => await DeclineAsync();
        _credential.SelectedIndexChanged += (_, _) => ShowClaims();
        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 20,
                Spacing = 14,
                Children =
                {
                    new Label { Text = "Requested by" },
                    _verifier,
                    new Label { Text = "Continue only if you are at this border post or carrier and expected this request.", TextColor = Colors.DarkOrange },
                    _credential,
                    new Label { Text = "Information to share. The authorisation's destination, validity and status are always shown to the verifier." },
                    _claims,
                    share,
                    decline,
                },
            },
        };
    }

    public void Load(PresentationPlan plan)
    {
        _plan = plan;
        _verifier.Text = new Uri(plan.Verifier).Host;
        _credential.ItemsSource = plan.Candidates.Select(c => $"{new Uri(c.Issuer).Host}, received {c.ReceivedAt.LocalDateTime:d MMM yyyy}").ToList();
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
            _claims.Children.Add(new Label { Text = "You hold no authorisation this verifier accepts." });
            return;
        }

        foreach (var claim in _plan.Request.RequestedClaims.Where(credential.DisclosableClaims.Contains))
        {
            var box = new CheckBox { IsChecked = true };
            _choices[claim] = box;
            _claims.Children.Add(new HorizontalStackLayout { Spacing = 8, Children = { box, new Label { Text = claim.Replace('_', ' '), VerticalOptions = LayoutOptions.Center } } });
        }

        if (_choices.Count == 0)
        {
            _claims.Children.Add(new Label { Text = "No personal details are requested." });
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
            await DisplayAlertAsync("Shared", "The verifier has your answer.", "OK");
            await Navigation.PopAsync();
        }
        catch (WalletException e)
        {
            await DisplayAlertAsync("Could not share", $"{e.Message} ({e.Code})", "OK");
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
