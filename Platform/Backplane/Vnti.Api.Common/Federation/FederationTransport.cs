using System.Net;
using System.Net.Http.Headers;
using Vnti.Core.Services.Messaging;

namespace Vnti.Api.Common.Federation;

/// <summary>Delivers a signed envelope to a peer deployment.</summary>
public interface IFederationTransport
{
    Task SendAsync(string recipient, string envelope, CancellationToken cancellationToken);
}

/// <summary>
/// HTTP POST of the compact JWS to the peer's federation endpoint (ADR-023), with the grant token when the peer is in
/// another country (ADR-047). TLS is the deployment's concern.
/// </summary>
public sealed class HttpFederationTransport(HttpClient httpClient, FederationOptions options, IGrantTokenSource grants, OwnCountry own) : IFederationTransport
{
    public const string Path = "/federation/v1/messages";
    public const string MediaType = "application/jose";

    /// <summary>Not Authorization: that header carries this deployment's own API tokens and is checked as one.</summary>
    public const string GrantHeader = "X-VNTI-Grant";

    public async Task SendAsync(string recipient, string envelope, CancellationToken cancellationToken)
    {
        var address = options.AddressOf(recipient) ?? throw new InvalidOperationException($"No address configured for peer '{recipient}'.");
        var country = Deployments.CountryOf(recipient);
        var grant = country is null || country == own.Code ? null : await grants.TokenAsync(country, null, cancellationToken);
        var (status, body) = await PostAsync(address, envelope, grant?.Token, cancellationToken);
        if (status == HttpStatusCode.Unauthorized && grant?.Token is { } refused)
        {
            // The token may have been issued under a key the peer has replaced since. Ask once for a new one.
            grant = await grants.TokenAsync(country!, refused, cancellationToken);
            (status, body) = grant.Token is null ? (status, body) : await PostAsync(address, envelope, grant.Token, cancellationToken);
        }

        if ((int)status is < 200 or > 299)
        {
            // Without a token the message is still sent: a peer that does not require grants yet accepts it on its signature.
            var token = grant is null || grant.Token is not null ? string.Empty : $" Grant token: {grant.Problem ?? $"no credential from {country} is stored"}.";
            throw new HttpRequestException($"Peer '{recipient}' answered {(int)status}: {body[..Math.Min(body.Length, 300)]}{token}");
        }
    }

    private async Task<(HttpStatusCode Status, string Body)> PostAsync(Uri address, string envelope, string? grantToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(address, Path)) { Content = new StringContent(envelope) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(MediaType);
        if (grantToken is not null)
        {
            request.Headers.Add(GrantHeader, grantToken);
        }

        using var response = await httpClient.SendAsync(request, cancellationToken);
        return (response.StatusCode, response.IsSuccessStatusCode ? string.Empty : await response.Content.ReadAsStringAsync(cancellationToken));
    }
}
