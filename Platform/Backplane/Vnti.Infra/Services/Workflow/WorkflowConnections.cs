using System.Net;
using System.Text;
using System.Text.Json;
using Vnti.Core.Services.Catalogue;

namespace Vnti.Infra.Services.Workflow;

/// <summary>
/// One outbound connection an HTTP step may call (ADR-038 D3, "named integrations"). Defined in the node's deployment
/// configuration under <c>Workflow:Connections:{name}</c>; the secret comes from the secret store through the same
/// configuration and is never shown, stored in a definition or written to a log.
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
}

public sealed class WorkflowConnectionOptions
{
    public const string Section = "Workflow";

    public Dictionary<string, WorkflowConnection> Connections { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Hosts a connection may point at. A connection to any other host is listed as blocked and never called.</summary>
    public List<string> AllowedHosts { get; set; } = [];
}

/// <summary>What the designer may know about a connection: never the secret, only whether one is configured.</summary>
public sealed record WorkflowConnectionView(string Name, string Host, string? Description, bool SecretConfigured, bool Allowed, string? Problem);

public sealed record HttpStepResult(string Result, int? Status, IReadOnlyDictionary<string, string> Outputs, string Detail);

/// <summary>Calls connections for HTTP steps: allowed hosts only, HTTPS outside development, no redirects, bounded response.</summary>
public sealed class SvcWorkflowHttp(HttpClient client, WorkflowConnectionOptions options)
{
    public const string ClientName = "workflow-http";
    public const int MaxResponseBytes = 64 * 1024;
    public const int MaxOutputLength = 200;

    public IReadOnlyList<WorkflowConnectionView> Connections() =>
        options.Connections.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => View(c.Key, c.Value)).ToList();

    public WorkflowConnectionView? Find(string name) => options.Connections.TryGetValue(name, out var c) ? View(name, c) : null;

    public async Task<HttpStepResult> CallAsync(HttpStepConfig step, IReadOnlyDictionary<string, string?> facts, CancellationToken cancellationToken)
    {
        if (!options.Connections.TryGetValue(step.Connection, out var connection) || View(step.Connection, connection) is not { Problem: null })
        {
            return new HttpStepResult("unavailable", null, new Dictionary<string, string>(), $"connection '{step.Connection}' is not configured or not allowed");
        }

        var uri = new Uri(new Uri(connection.BaseUrl.TrimEnd('/') + "/"), step.Path.TrimStart('/'));
        if (!string.Equals(uri.Host, new Uri(connection.BaseUrl).Host, StringComparison.OrdinalIgnoreCase))
        {
            return new HttpStepResult("unavailable", null, new Dictionary<string, string>(), "the path left the connection's host");
        }

        using var request = new HttpRequestMessage(new HttpMethod(step.Method), uri);
        if (!string.IsNullOrEmpty(connection.AuthHeader) && !string.IsNullOrEmpty(connection.Secret))
        {
            request.Headers.TryAddWithoutValidation(connection.AuthHeader, string.IsNullOrEmpty(connection.AuthScheme) ? connection.Secret : $"{connection.AuthScheme} {connection.Secret}");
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
                        return new HttpStepResult(ActivityResults.Failed, status, outputs, $"{step.Method} {step.Connection}{step.Path}: {status}, response is not JSON");
                    }
                }
            }

            return new HttpStepResult(success ? ActivityResults.Passed : ActivityResults.Failed, status, outputs, $"{step.Method} {step.Connection}{step.Path}: {status}");
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return new HttpStepResult("unavailable", null, new Dictionary<string, string>(), $"{step.Method} {step.Connection}{step.Path}: no response ({e.GetType().Name})");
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
        if (!Uri.TryCreate(connection.BaseUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http") || !string.IsNullOrEmpty(uri.UserInfo))
        {
            return new WorkflowConnectionView(name, string.Empty, connection.Description, !string.IsNullOrEmpty(connection.Secret), false, "base address is not an absolute http(s) address");
        }

        var allowed = options.AllowedHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase);
        var problem = !allowed ? $"host {uri.Host} is not in Workflow:AllowedHosts"
            : uri.Scheme != "https" && !IsLocal(uri) ? "only HTTPS is allowed outside a local simulator"
            : null;
        return new WorkflowConnectionView(name, uri.Host, connection.Description, !string.IsNullOrEmpty(connection.Secret), allowed, problem);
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
