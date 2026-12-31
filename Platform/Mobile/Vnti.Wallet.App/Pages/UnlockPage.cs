using Microsoft.Maui.Controls.Shapes;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The app is locked (ADR-096): the phone confirms the person with the fingerprint, face or screen lock it already knows. Shown
/// at the start, and over the app after five minutes away; what was open and typed below stays. It opens this account on this
/// phone only and is not the identity check.
/// </summary>
internal sealed class UnlockPage : ContentPage
{
    private readonly SessionVault _vault;
    private readonly Func<Task> _opened;
    private readonly Action<string?> _password;
    private readonly Label _problem = Accounts.Problem();
    private readonly Button _open = new() { Text = L.T("app.unlock.open") };
    private bool _asked;
    private bool _asking;

    /// <param name="opened">What to do once the phone confirmed the person.</param>
    /// <param name="password">To the sign-in with the password; told why when the unlock ended.</param>
    /// <param name="other">Another person: this sign-in is forgotten.</param>
    public UnlockPage(SessionVault vault, Func<Task> opened, Action<string?> password, Action other)
    {
        _vault = vault;
        _opened = opened;
        _password = password;
        var circle = new Border { WidthRequest = 112, HeightRequest = 112, StrokeThickness = 0, StrokeShape = new Ellipse(), HorizontalOptions = LayoutOptions.Center, Content = SignInFrame.Fingerprint(56, "Primary") };
        circle.SetDynamicResource(BackgroundColorProperty, "Tint");
        circle.Tapped(AskAsync);
        SemanticProperties.SetDescription(circle, L.T("app.unlock.open"));
        _open.Clicked += async (_, _) => await AskAsync();
        var words = new Button { Text = L.T("app.unlock.password"), Style = Ui.Style("SecondaryButton") };
        words.Clicked += (_, _) => password(null);
        var another = new Button { Text = L.T("app.unlock.other", ("name", vault.Owner)), Style = Ui.Style("LinkButton"), HorizontalOptions = LayoutOptions.Center };
        another.Clicked += (_, _) => other();
        SignInFrame.Apply(this, L.T("app.unlock.hello", ("name", vault.Owner)), L.T("login.keptBy", ("country", Countries.Name(AppSettings.HomeCountry))), null,
            new BoxView { HeightRequest = 28, Color = Colors.Transparent },
            circle,
            new Label { Text = L.T("app.unlock.title"), FontSize = 20, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center },
            new Label { Text = L.T("app.unlock.how"), Style = Ui.Caption, HorizontalTextAlignment = TextAlignment.Center },
            _problem,
            new BoxView { HeightRequest = 28, Color = Colors.Transparent },
            _open,
            words,
            another);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_asked)
        {
            _asked = true;
            await AskAsync();
        }
    }

    /// <summary>There is no way past this page but its own.</summary>
    protected override bool OnBackButtonPressed() => true;

    private async Task AskAsync()
    {
        if (_asking)
        {
            return;
        }

        _asking = true;
        _open.IsEnabled = false;
        try
        {
            _problem.Show(null);
            var answer = await _vault.OpenAsync();
            switch (answer.Result)
            {
                case LockResult.Opened:
                    await _opened();
                    break;
                case LockResult.Changed:
                    _password(L.T("app.unlock.changed"));
                    break;
                default:
                    _problem.Show(answer.Problem);
                    break;
            }
        }
        finally
        {
            _asking = false;
            _open.IsEnabled = true;
        }
    }
}
