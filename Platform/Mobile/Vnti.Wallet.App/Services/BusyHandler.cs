using Vnti.Wallet.App.Pages;

namespace Vnti.Wallet.App.Services;

/// <summary>Shows the waiting screen for every service call the traveller waits for (FR-APP-065), unless the call is marked quiet.</summary>
public sealed class BusyHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    /// <summary>For calls under a screen with instructions of its own: the opening, and the passport chip reading.</summary>
    public static readonly HttpRequestOptionsKey<bool> Quiet = new("vnti.quiet");

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Options.TryGetValue(Quiet, out var quiet) && quiet)
        {
            return await base.SendAsync(request, cancellationToken);
        }

        using var _ = Busy.Start();
        return await base.SendAsync(request, cancellationToken);
    }
}
