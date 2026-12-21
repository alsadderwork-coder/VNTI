using System.Net;
using System.Text;
using System.Text.Json;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Catalogue;
using Vnti.Infra.Caching;
using Vnti.Infra.Security;
using ZiggyCreatures.Caching.Fusion;

namespace Vnti.Infra.Services.Workflow;

/// <summary>
/// One outbound connection an HTTP step may call (ADR-038 D3, "named integrations"). Defined in the node's deployment
/// configuration under <c>Workflow:Connections:{name}</c>, or (OP item 26) in the government portal under dual
/// control. The secret is never shown, stored in a definition or written to a log.
/// </summary>
public sealed class WorkflowConnection
{
    public string BaseUrl { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>Header that carries the secret, for example Authorization or X-Api-Key. No header when empty.</summary>
    public string? AuthHeader { get; set; }

    /// <summary>Prefix before the secret in <see cref="AuthHeader"/>, for example Bearer.</summary>
    public string? AuthScheme { get; set; }

    public string? Secret { get; set; }

    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>Ahmad 21 Dec 2026: an HTTP step may send personal data (names, date of birth, passport, answers) only to a connection with this set.</summary>
    public bool PersonalData { get; set; }

    /// <summary>OP item 26: a portal connection names the one host it may call; empty for deployment connections.</summary>
    public string? AllowedHost { get; set; }

    /// <summary>OP item 26: a portal connection's secret as stored (encrypted); opened only when a call is made.</summary>
    public string? SecretProtected { get; set; }

    /// <summary>Where the connection is defined: "deployment" or "portal".</summary>
    public string Source { get; set; } = WorkflowConnectionSources.Deployment;
}

public static class WorkflowConnectionSources
{
    public const string Deployment = "deployment";
    public const string Portal = "portal";
}

/// <summary>
/// The portal connections in force (OP item 26), read from this deployment's database. Only the encrypted secret is
/// cached, so a distributed cache level never holds a secret in clear.
/// </summary>
public sealed class WorkflowConnectionsCache(ISessionFactory store, IFusionCache cache)
{
    public const string Key = "workflow:connections";
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(10);

    private readonly FusionCacheEntryOptions Options = CacheKeys.Reference(Ttl, cache);

    public ValueTask<Dictionary<string, WorkflowConnection>> GetAsync(CancellationToken cancellationToken) =>
        cache.GetOrSetAsync<Dictionary<string, WorkflowConnection>>(Key, (_, ct) => LoadAsync(ct), Options, cancellationToken);

    private async Task<Dictionary<string, WorkflowConnection>> LoadAsync(CancellationToken cancellationToken)
    {
        using var session = store.OpenStatelessSession();
        var applied = await session.Query<WorkflowConnectionChange>().Where(c => c.Status == AdapterSettingStatus.Applied && !c.Removal).ToListAsync(cancellationToken);
        return applied.ToDictionary(c => c.Name, c => new WorkflowConnection
        {
            BaseUrl = c.BaseUrl,
            AllowedHost = c.AllowedHost,
            Description = c.Description,
            AuthHeader = c.AuthHeader,
            AuthScheme = c.AuthScheme,
            SecretProtected = c.SecretProtected,
            TimeoutSeconds = c.TimeoutSeconds,
            PersonalData = c.PersonalData,
            Source = WorkflowConnectionSources.Portal,
        }, StringComparer.Ordinal);
    }

    public ValueTask InvalidateAsync() => cache.RemoveAsync(Key);
}

public sealed class WorkflowConnectionOptions
{
    public const string Section = "Workflow";

    public Dictionary<string, WorkflowConnection> Connections { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Hosts a connection may point at. A connection to any other host is listed as blocked and never called.</summary>
    public List<string> AllowedHosts { get; set; } = [];
}

/// <summary>What the designer may know about a connection: never the secret, only whether one is configured.</summary>
public sealed record WorkflowConnectionView(string Name, string Host, string? Description, bool SecretConfigured, bool Allowed, string? Problem, string Source = WorkflowConnectionSources.Deployment, bool PersonalData = false);

public sealed record HttpStepResult(string Result, int? Status, IReadOnlyDictionary<string, string> Outputs, string Detail);

/// <summary>Calls connections for HTTP steps: allowed hosts only, HTTPS outside development, no redirects, bounded response.</summary>
public sealed class SvcWorkflowHttp(HttpClient client, WorkflowConnectionOptions options, WorkflowConnectionsCache portal, FieldProtector protector)
{
    public const string ClientName = "workflow-http";
    public const int MaxResponseBytes = 64 * 1024;
    public const int MaxOutputLength = 200;

    /// <summary>Deployment connections first; a portal connection may not take a deployment connection's name.</summary>
    public async Task<IReadOnlyDictionary<string, WorkflowConnection>> AllAsync(CancellationToken cancellationToken)
    {
        var all = new Dictionary<string, WorkflowConnection>(options.Connections, StringComparer.Ordinal);
        foreach (var (name, connection) in await portal.GetAsync(cancellationToken))
        {
            all.TryAdd(name, connection);
        }

        return all;
    }

    public bool IsDeploymentName(string name) => options.Connections.ContainsKey(name);

    public async Task<IReadOnlyList<WorkflowConnectionView>> ConnectionsAsync(CancellationToken cancellationToken) =>
        (await AllAsync(cancellationToken)).OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => View(c.Key, c.Value)).ToList();

    public async Task<WorkflowConnectionView?> FindAsync(string name, CancellationToken cancellationToken) => Find(name, await AllAsync(cancellationToken));

    public WorkflowConnectionView? Find(string name, IReadOnlyDictionary<string, WorkflowConnection> all) => all.TryGetValue(name, out var c) ? View(name, c) : null;

    public async Task<HttpStepResult> CallAsync(HttpStepConfig step, IReadOnlyDictionary<string, string?> facts, CancellationToken cancellationToken)
    {
        if (!(await AllAsync(cancellationToken)).TryGetValue(step.Connection, out var connection) || View(step.Connection, connection) is not { Problem: null })
        {
            return new HttpStepResult("unavailable", null, new Dictionary<string, string>(), $"connection '{step.Connection}' is not configured or not allowed");
        }

        var uri = new Uri(new Uri(connection.BaseUrl.TrimEnd('/') + "/"), step.Path.TrimStart('/'));
        if (!string.Equals(uri.Host, new Uri(connection.BaseUrl).Host, StringComparison.OrdinalIgnoreCase))
        {
            return new HttpStepResult("unavailable", null, new Dictionary<string, string>(), "the path left the connection's host");
        }

        // Ahmad 21 Dec 2026: personal data goes only to a connection approved for it; the call is not made otherwise.
        var personal = step.PersonalFields().Select(f => f.Name).ToList();
        if (personal.Count > 0 && (!connection.PersonalData || step.Method == "GET"))
        {
            return new HttpStepResult("unavailable", null, new Dictionary<string, string>(), connection.PersonalData
                ? "personal data is sent only in a POST or PUT body"
                : $"connection '{step.Connection}' is not approved to receive personal data");
        }

        var sent = personal.Count == 0 ? string.Empty : $"; personal data sent: {string.Join(", ", personal)}";
        using var request = new HttpRequestMessage(new HttpMethod(step.Method), uri);
        var secret = connection.SecretProtected is { Length: > 0 } stored ? protector.Unprotect(stored) : connection.Secret;
        if (!string.IsNullOrEmpty(connection.AuthHeader) && !string.IsNullOrEmpty(secret))
        {
            request.Headers.TryAddWithoutValidation(connection.AuthHeader, string.IsNullOrEmpty(connection.AuthScheme) ? secret : $"{connection.AuthScheme} {secret}");
        }

        if (step.Method != "GET")
        {
            var body = (step.Body ?? []).ToDictionary(f => f.Name, f => facts.TryGetValue(f.Fact, out var v) ? v : null, StringComparer.Ordinal);
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(connection.TimeoutSeconds, 1, 60)));
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var status = (int)response.StatusCode;
            var success = step.SuccessCodes is { Count: > 0 } codes ? codes.Contains(status) : response.IsSuccessStatusCode;
            var outputs = new Dictionary<string, string>(StringComparer.Ordinal);
            if (step.Outputs is { Count: > 0 } && success)
            {
                var bytes = await ReadBoundedAsync(response, timeout.Token);
                if (bytes is not null)
                {
                    try
                    {
                        using var json = JsonDocument.Parse(bytes);
                        foreach (var output in step.Outputs)
                        {
                            if (Resolve(json.RootElement, output.Path) is { } value)
                            {
                                outputs[output.Name] = value.Length > MaxOutputLength ? value[..MaxOutputLength] : value;
                            }
                        }
                    }
                    catch (JsonException)
                    {
                        return new HttpStepResult(ActivityResults.Failed, status, outputs, $"{step.Method} {step.Connection}{step.Path}: {status}, response is not JSON{sent}");
                    }
                }
            }

            return new HttpStepResult(success ? ActivityResults.Passed : ActivityResults.Failed, status, outputs, $"{step.Method} {step.Connection}{step.Path}: {status}{sent}");
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return new HttpStepResult("unavailable", null, new Dictionary<string, string>(), $"{step.Method} {step.Connection}{step.Path}: no response ({e.GetType().Name}){sent}");
        }
    }

    /// <summary>RFC 6901 JSON pointer to a scalar, as text; null when it does not resolve or is not a scalar.</summary>
    public static string? Resolve(JsonElement root, string path)
    {
        var current = root;
        foreach (var raw in path.Split('/').Skip(1))
        {
            var token = raw.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
            if (current.ValueKind == JsonValueKind.Object && current.TryGetProperty(token, out var next))
            {
                current = next;
            }
            else if (current.ValueKind == JsonValueKind.Array && int.TryParse(token, out var index) && index >= 0 && index < current.GetArrayLength())
            {
                current = current[index];
            }
            else
            {
                return null;
            }
        }

        return current.ValueKind switch
        {
            JsonValueKind.String => current.GetString(),
            JsonValueKind.Number => current.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null,
        };
    }

    private WorkflowConnectionView View(string name, WorkflowConnection connection)
    {
        var hasSecret = !string.IsNullOrEmpty(connection.Secret) || !string.IsNullOrEmpty(connection.SecretProtected);
        if (!Uri.TryCreate(connection.BaseUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http") || !string.IsNullOrEmpty(uri.UserInfo))
        {
            return new WorkflowConnectionView(name, string.Empty, connection.Description, hasSecret, false, "base address is not an absolute http(s) address", connection.Source, connection.PersonalData);
        }

        var problem = HostProblem(uri, connection.AllowedHost, connection.Source == WorkflowConnectionSources.Portal);
        return new WorkflowConnectionView(name, uri.Host, connection.Description, hasSecret, problem is null || !problem.StartsWith("host", StringComparison.Ordinal), problem, connection.Source, connection.PersonalData);
    }

    /// <summary>
    /// Why a base address may not be called, or null. A deployment connection's host must be in Workflow:AllowedHosts.
    /// A portal connection's host must equal the host it names, and, when the deployment lists allowed hosts, be one
    /// of them too (the deployment list stays the outer bound).
    /// </summary>
    public string? HostProblem(Uri uri, string? allowedHost, bool portalConnection)
    {
        if (portalConnection)
        {
            if (!string.Equals(uri.Host, allowedHost, StringComparison.OrdinalIgnoreCase))
            {
                return $"host {uri.Host} is not the connection's allowed host";
            }

            if (options.AllowedHosts.Count > 0 && !options.AllowedHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase))
            {
                return $"host {uri.Host} is not in Workflow:AllowedHosts";
            }
        }
        else if (!options.AllowedHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase))
        {
            return $"host {uri.Host} is not in Workflow:AllowedHosts";
        }

        return uri.Scheme != "https" && !IsLocal(uri) ? "only HTTPS is allowed outside a local simulator" : null;
    }

    private static bool IsLocal(Uri uri) =>
        uri.IsLoopback || uri.Host is "simulators" || uri.Host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase) || (IPAddress.TryParse(uri.Host, out var ip) && IPAddress.IsLoopback(ip));

    private static async Task<byte[]?> ReadBoundedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength is > MaxResponseBytes)
        {
            return null;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[MaxResponseBytes + 1];
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read), cancellationToken);
            if (n == 0)
            {
                break;
            }

            read += n;
        }

        return read > MaxResponseBytes ? null : buffer[..read];
    }
}
