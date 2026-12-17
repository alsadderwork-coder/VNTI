using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Contracts.Federation;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Exchange;

namespace Vnti.Api.Common.Federation;

/// <summary>Gives the sender of a federation message the grant token of the country it writes to (ADR-047).</summary>
public interface IGrantTokenSource
{
    /// <param name="rejected">A token the country just refused as invalid, so it is not handed out again.</param>
    Task<PartnerToken> TokenAsync(string country, string? rejected, CancellationToken cancellationToken);
}

/// <summary>
/// In a node: uses the credential the other country gave and asks that country's node for a token. Nothing else in this
/// country asks for tokens, so a one-time code is never used twice.
/// </summary>
public sealed class NodeGrantTokenSource(IServiceScopeFactory scopes, IHttpClientFactory clients, FederationOptions options) : IGrantTokenSource
{
    public const string ClientName = "federation-grants";
    public const string TokenPath = "/integration/v1/token";

    private sealed record Answer(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);

    public async Task<PartnerToken> TokenAsync(string country, string? rejected, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<SvcPartnerAccess>().TokenAsync(country, rejected, (id, secret, code, ct) => FetchAsync(country, id, secret, code, ct), cancellationToken);
        await scope.ServiceProvider.GetRequiredService<UnitOfWork>().CommitAsync(cancellationToken);
        return result;
    }

    private async Task<PartnerTokenAnswer> FetchAsync(string country, string clientId, string secret, string code, CancellationToken cancellationToken)
    {
        if (options.TokenEndpointFor(country) is not { } endpoint)
        {
            return new PartnerTokenAnswer(null, 0, $"no address configured for {country}'s node");
        }

        using var client = clients.CreateClient(ClientName);
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = clientId,
            ["client_secret"] = secret,
            ["totp"] = code,
        });
        using var response = await client.PostAsync(endpoint, form, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return new PartnerTokenAnswer(null, 0, $"{country} refused the credential (HTTP {(int)response.StatusCode})");
        }

        try
        {
            var answer = await response.Content.ReadFromJsonAsync<Answer>(cancellationToken);
            return answer is { AccessToken.Length: > 0 } ? new PartnerTokenAnswer(answer.AccessToken, answer.ExpiresIn, null) : new PartnerTokenAnswer(null, 0, $"{country} answered without a token");
        }
        catch (JsonException)
        {
            return new PartnerTokenAnswer(null, 0, $"{country} answered something that is not a token");
        }
    }
}

/// <summary>
/// In a traveller service: asks the country's own node with a signed request and keeps the token in memory until it is
/// nearly due. The traveller service never holds another country's credential.
/// </summary>
public sealed class HomeGrantTokenSource(IHttpClientFactory clients, FederationOptions options, EnvelopeSigner signer, OwnCountry own, TimeProvider timeProvider) : IGrantTokenSource
{
    public const string Path = "/federation/v1/peer-token";

    private readonly Dictionary<string, PartnerToken> _held = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public async Task<PartnerToken> TokenAsync(string country, string? rejected, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_held.TryGetValue(country, out var held) && held.Token != rejected && held.ExpiresAt > timeProvider.GetUtcNow() + SvcPartnerAccess.RenewBefore / 2)
            {
                return held;
            }

            _held.Remove(country);
        }

        var node = Deployments.Node(own.Code);
        if (options.AddressOf(node) is not { } address)
        {
            return new PartnerToken(null, null, $"no address configured for '{node}'");
        }

        var request = signer.Sign(node, new FederationMessage(MessageTypes.PeerTokenRequest, MessagePurposes.CountryAccess, country, JsonSerializer.SerializeToElement(new PeerTokenRequestV1(country, rejected), Outbox.JsonOptions)));
        using var client = clients.CreateClient(NodeGrantTokenSource.ClientName);
        using var content = new StringContent(request);
        content.Headers.ContentType = new MediaTypeHeaderValue(HttpFederationTransport.MediaType);
        try
        {
            using var response = await client.PostAsync(new Uri(address, Path), content, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return new PartnerToken(null, null, $"this country's node answered {(int)response.StatusCode} to the token request");
            }

            var answer = await response.Content.ReadFromJsonAsync<PeerTokenV1>(Outbox.JsonOptions, cancellationToken);
            var result = new PartnerToken(answer?.Token, answer?.ExpiresAt, answer?.Problem);
            if (result.Token is not null)
            {
                lock (_gate)
                {
                    _held[country] = result;
                }
            }

            return result;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return new PartnerToken(null, null, $"this country's node cannot be reached: {exception.Message}");
        }
    }
}
