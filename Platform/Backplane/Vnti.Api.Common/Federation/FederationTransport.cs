using System.Net.Http.Headers;

namespace Vnti.Api.Common.Federation;

/// <summary>Delivers a signed envelope to a peer deployment.</summary>
public interface IFederationTransport
{
    Task SendAsync(string recipient, string envelope, CancellationToken cancellationToken);
}

/// <summary>HTTP POST of the compact JWS to the peer's federation endpoint (ADR-023). TLS is the deployment's concern.</summary>
public sealed class HttpFederationTransport(HttpClient httpClient, FederationOptions options) : IFederationTransport
{
    public const string Path = "/federation/v1/messages";
    public const string MediaType = "application/jose";

    public async Task SendAsync(string recipient, string envelope, CancellationToken cancellationToken)
    {
        // Environment variables cannot carry ':' portably, so "node-JM" and "node_JM" are accepted for "node:JM"
        // (Kubernetes envFrom needs the underscore form on clusters without relaxed variable names).
        if (!options.Peers.TryGetValue(recipient, out var baseUrl)
            && !options.Peers.TryGetValue(recipient.Replace(':', '-'), out baseUrl)
            && !options.Peers.TryGetValue(recipient.Replace(':', '_'), out baseUrl))
        {
            throw new InvalidOperationException($"No address configured for peer '{recipient}'.");
        }

        using var content = new StringContent(envelope);
        content.Headers.ContentType = new MediaTypeHeaderValue(MediaType);
        using var response = await httpClient.PostAsync(new Uri(new Uri(baseUrl), Path), content, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"Peer '{recipient}' answered {(int)response.StatusCode}: {body[..Math.Min(body.Length, 300)]}");
        }
    }
}
