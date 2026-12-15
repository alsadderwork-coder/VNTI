using Vnti.Credentials;
using Vnti.Wallet.App.Pages;
using Vnti.Wallet.Core;

namespace Vnti.Wallet.App.Services;

/// <summary>
/// Routes a wallet link (opened from the traveller portal, a QR code or pasted) to issuance or presentation.
/// Links are untrusted input: Vnti.Wallet.Core validates them, and nothing is sent before the traveller confirms
/// a presentation. Custom schemes can be claimed by any installed app (ADR-026 assumption A27).
/// </summary>
public sealed class DeepLinkRouter(WalletClient wallet, IServiceProvider services)
{
    public event EventHandler? CredentialsChanged;

    public Task OpenAsync(string link) => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        var page = Shell.Current?.CurrentPage;
        try
        {
            if (link.StartsWith(CredentialProtocol.CredentialOfferScheme, StringComparison.Ordinal))
            {
                var credential = await wallet.ReceiveOfferAsync(link, null, CancellationToken.None);
                CredentialsChanged?.Invoke(this, EventArgs.Empty);
                await Alert(page, "Authorisation added", $"Issued by {new Uri(credential.Issuer).Host}.");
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
                await Alert(page, "Not a wallet link", "This link is neither a credential offer nor a presentation request.");
            }
        }
        catch (WalletException e)
        {
            await Alert(page, "Could not complete", $"{e.Message} ({e.Code})");
        }
        catch (HttpRequestException)
        {
            await Alert(page, "No connection", "The issuer or verifier could not be reached. Try again when online.");
        }
    });

    private static Task Alert(Page? page, string title, string message) =>
        page is null ? Task.CompletedTask : page.DisplayAlertAsync(title, message, "OK");
}
