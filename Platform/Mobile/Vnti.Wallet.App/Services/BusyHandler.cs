using Vnti.Wallet.App.Pages;

namespace Vnti.Wallet.App.Services;

/// <summary>Every service call passes here: it shows the waiting screen (FR-APP-065) unless the call is marked quiet, and gives one kind of error for a lost connection.</summary>
public sealed class BusyHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    /// <summary>For calls under a screen with instructions of its own: the opening, and the passport chip reading.</summary>
    public static readonly HttpRequestOptionsKey<bool> Quiet = new("vnti.quiet");

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Options.TryGetValue(Quiet, out var quiet) && quiet)
        {
            return await SendWholeAsync(request, cancellationToken);
        }

        using var _ = Busy.Start();
        return await SendWholeAsync(request, cancellationToken);
    }

    /// <summary>
    /// Reads the whole answer, and reports every broken connection as HttpRequestException. Android's message handler lets
    /// others through (System.Net.WebException for a reset connection), which no caller expects. The same happens when the
    /// time is over or the call is stopped ("Socket closed"): that is reported as a stopped call, as on every other system.
    /// </summary>
    private async Task<HttpResponseMessage> SendWholeAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage? response = null;
        try
        {
            response = await base.SendAsync(request, cancellationToken);
            await response.Content.LoadIntoBufferAsync(cancellationToken);
            return response;
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested && IsBrokenConnection(e))
        {
            response?.Dispose();
            throw new HttpRequestException(HttpRequestError.ConnectionError, "The connection was lost.", e);
        }
        catch (Exception e) when (IsBrokenConnection(e))
        {
            response?.Dispose();
            throw new TaskCanceledException("The call was stopped.", e, cancellationToken);
        }
        catch
        {
            response?.Dispose();
            throw;
        }
    }

    private static bool IsBrokenConnection(Exception error) => error is System.Net.WebException or IOException
#if ANDROID
        or Java.IO.IOException
#endif
        ;
}
