using Vnti.Contracts.Credentials;
using Vnti.Wallet.App.Pages;
using Vnti.Wallet.Core;

namespace Vnti.Wallet.App.Services;

/// <summary>
/// Routes a wallet link (tapped, scanned or pasted) to issuance or presentation. Links are untrusted input:
/// Vnti.Wallet.Core validates them, and nothing is presented before the traveller confirms. Issuance prefers
/// the authorisation code flow (sign in to VNTI in the browser, HAIP); an offer opened on another device can
/// use the pre-authorised code with the transaction code the traveller had e-mailed (ADR-027). From the application page the
/// traveller is signed in already, so the app has the code e-mailed by itself and asks for it (ADR-089).
/// </summary>
public sealed class DeepLinkRouter(WalletClient wallet, IServiceProvider services)
{
    public event EventHandler? CredentialsChanged;

    public static bool IsWalletLink(string? link) =>
        link is not null && (link.StartsWith(CredentialProtocol.CredentialOfferScheme, StringComparison.Ordinal) || link.StartsWith(Openid4Vp.Scheme, StringComparison.Ordinal));

    public Task OpenAsync(string link) => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        var page = Shell.Current?.CurrentPage;
        if (page is null)
        {
            return;
        }

        await Ui.RunAsync(page, null, async () =>
        {
            if (link.StartsWith(CredentialProtocol.CredentialOfferScheme, StringComparison.Ordinal))
            {
                await AddFromOfferAsync(link, page);
            }
            else if (link.StartsWith(Openid4Vp.Scheme, StringComparison.Ordinal))
            {
                var plan = await wallet.PreparePresentationAsync(link, CancellationToken.None);
                var present = services.GetRequiredService<PresentPage>();
                present.Load(plan);
                await Shell.Current!.Navigation.PushAsync(present);
            }
            else
            {
                await page.DisplayAlertAsync(L.T("app.wallet.openLink"), L.T("app.wallet.badLink"), L.T("app.ok"));
            }
        });
    });

    public async Task AddFromOfferAsync(string link, Page page, Func<Task>? sendCode = null)
    {
        var offer = await wallet.ReadOfferAsync(link, CancellationToken.None);
        var useCode = false;
        if (offer.PreAuthorizedCode is not null && offer.TxCode is not null)
        {
            useCode = sendCode is not null || !offer.AuthorizationCodeGrant
                || await page.DisplayAlertAsync(L.T("applications.wallet.title"), L.T("app.wallet.confirmHow"), L.T("app.wallet.enterCode"), L.T("app.first.login"));
        }
        else if (!offer.AuthorizationCodeGrant)
        {
            useCode = true;
        }

        StoredCredential credential;
        if (useCode)
        {
            string? code = null;
            if (offer.TxCode is { } requirement)
            {
                if (sendCode is not null)
                {
                    await sendCode();
                }

                code = await page.DisplayPromptAsync(L.T("app.wallet.enterCode"), sendCode is not null ? L.T("app.wallet.codeSent") : requirement.Description ?? L.T("app.wallet.codeBody"), L.T("app.wallet.add"), L.T("ui.cancel"), maxLength: requirement.Length ?? 8, keyboard: requirement.InputMode == "numeric" ? Keyboard.Numeric : Keyboard.Text);
                if (string.IsNullOrWhiteSpace(code))
                {
                    return;
                }
            }

            credential = await wallet.ReceiveOfferAsync(link, code?.Trim(), CancellationToken.None);
        }
        else
        {
            using var session = await wallet.BeginAuthorizationAsync(offer.CredentialIssuer, offer.IssuerState, offer.CredentialConfigurationIds, CancellationToken.None);
            var result = await WebAuthenticator.Default.AuthenticateAsync(new WebAuthenticatorOptions
            {
                Url = new Uri(session.AuthorizationUrl),
                CallbackUrl = new Uri(session.RedirectUri),
            });
            var query = string.Join('&', result.Properties.Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value)}"));
            credential = await wallet.CompleteAuthorizationAsync(session, $"{session.RedirectUri}?{query}", CancellationToken.None);
        }

        CredentialsChanged?.Invoke(this, EventArgs.Empty);
        await page.DisplayAlertAsync(L.T("app.wallet.added"), L.T("app.wallet.addedBody", ("issuer", new Uri(credential.Issuer).Host)), L.T("app.ok"));
    }
}
