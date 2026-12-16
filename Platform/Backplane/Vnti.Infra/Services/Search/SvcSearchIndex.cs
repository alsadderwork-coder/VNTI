using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpenSearch.Net;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Search;

/// <summary>A page of search hits: ids and the indexed fields, newest first.</summary>
public sealed record SearchPage(long Total, IReadOnlyList<JsonElement> Items);

/// <summary>
/// The country's OpenSearch indices (ADR-045): {prefix}-{country}-{index}. One deployment writes only its own
/// country's indices; nothing here reads another country's. Creates an index with its mapping on first use.
/// </summary>
public sealed partial class SvcSearchIndex
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly OpenSearchLowLevelClient _client;
    private readonly OpenSearchSettings _settings;
    private readonly string _country;
    private readonly ILogger<SvcSearchIndex> _logger;
    private readonly ConcurrentDictionary<string, bool> _ready = new(StringComparer.Ordinal);

    public SvcSearchIndex(OpenSearchSettings settings, string countryCode, ILogger<SvcSearchIndex> logger)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
        _country = countryCode.ToLowerInvariant();
        _logger = logger;
        var connection = new ConnectionConfiguration(new Uri(settings.Url))
            .RequestTimeout(TimeSpan.FromSeconds(10))
            .ThrowExceptions(false);
        if (!string.IsNullOrEmpty(settings.Username))
        {
            connection = connection.BasicAuthentication(settings.Username, settings.Password);
        }

        _client = new OpenSearchLowLevelClient(connection);
    }

    public bool Enabled => _settings.IsEnabled;

    public string IndexName(ISearchSyncStrategy strategy)
    {
        ArgumentNullException.ThrowIfNull(strategy);
        return $"{_settings.IndexPrefix}-{_country}-{strategy.Index}".ToLowerInvariant();
    }

    public async Task IndexAsync(ISearchSyncStrategy strategy, Guid id, IReadOnlyDictionary<string, object?> document, CancellationToken cancellationToken)
    {
        var index = await EnsureIndexAsync(strategy, cancellationToken);
        var response = await _client.IndexAsync<StringResponse>(index, id.ToString("N"), PostData.String(JsonSerializer.Serialize(document, Json)), ctx: cancellationToken);
        Check(response, "index", index);
    }

    public async Task DeleteAsync(ISearchSyncStrategy strategy, Guid id, CancellationToken cancellationToken)
    {
        var index = await EnsureIndexAsync(strategy, cancellationToken);
        var response = await _client.DeleteAsync<StringResponse>(index, id.ToString("N"), ctx: cancellationToken);
        if (response.HttpStatusCode != 404)
        {
            Check(response, "delete", index);
        }
    }

    public async Task BulkIndexAsync(ISearchSyncStrategy strategy, IReadOnlyList<IReadOnlyDictionary<string, object?>> documents, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(documents);
        if (documents.Count == 0)
        {
            return;
        }

        var index = await EnsureIndexAsync(strategy, cancellationToken);
        var body = new StringBuilder();
        foreach (var document in documents)
        {
            var id = document["id"] is Guid guid ? guid.ToString("N") : Convert.ToString(document["id"], System.Globalization.CultureInfo.InvariantCulture);
            body.Append(JsonSerializer.Serialize(new { index = new { _index = index, _id = id } }, Json)).Append('\n');
            body.Append(JsonSerializer.Serialize(document, Json)).Append('\n');
        }

        var response = await _client.BulkAsync<StringResponse>(PostData.String(body.ToString()), ctx: cancellationToken);
        Check(response, "bulk", index);
        using var result = JsonDocument.Parse(response.Body);
        if (result.RootElement.TryGetProperty("errors", out var errors) && errors.GetBoolean())
        {
            throw new InvalidOperationException($"OpenSearch bulk into {index} reported item errors.");
        }
    }

    /// <summary>Searches one index: free text over the keyword fields, exact filters, newest first.</summary>
    public async Task<SearchPage> SearchAsync(ISearchSyncStrategy strategy, string? text, IReadOnlyDictionary<string, string> filters, string sortField, int page, int pageSize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(strategy);
        ArgumentNullException.ThrowIfNull(filters);
        var index = await EnsureIndexAsync(strategy, cancellationToken);
        var must = new List<object>();
        if (!string.IsNullOrWhiteSpace(text))
        {
            var fields = strategy.Fields.Where(f => f.Value == SearchFieldType.Keyword).Select(f => f.Key).ToArray();
            must.Add(new { query_string = new { query = $"*{EscapeQuery(text.Trim())}*", fields, analyze_wildcard = false } });
        }

        foreach (var (field, value) in filters)
        {
            if (!strategy.Fields.ContainsKey(field))
            {
                throw new ArgumentException($"Unknown search field {field}.", nameof(filters));
            }

            must.Add(new { term = new Dictionary<string, object> { [field] = value } });
        }

        var query = new
        {
            from = Math.Max(0, page - 1) * pageSize,
            size = pageSize,
            track_total_hits = true,
            sort = new object[] { new Dictionary<string, object> { [sortField] = new { order = "desc", unmapped_type = "date" } } },
            query = new { @bool = new { must } },
        };
        var response = await _client.SearchAsync<StringResponse>(index, PostData.String(JsonSerializer.Serialize(query, Json)), ctx: cancellationToken);
        Check(response, "search", index);
        using var result = JsonDocument.Parse(response.Body);
        var hits = result.RootElement.GetProperty("hits");
        var total = hits.GetProperty("total").GetProperty("value").GetInt64();
        var items = hits.GetProperty("hits").EnumerateArray().Select(h => h.GetProperty("_source").Clone()).ToList();
        return new SearchPage(total, items);
    }

    /// <summary>Drops one index (before a full rebuild).</summary>
    public async Task DropAsync(ISearchSyncStrategy strategy, CancellationToken cancellationToken)
    {
        var index = IndexName(strategy);
        var response = await _client.Indices.DeleteAsync<StringResponse>(index, ctx: cancellationToken);
        if (response.HttpStatusCode != 404)
        {
            Check(response, "drop", index);
        }

        _ready.TryRemove(index, out _);
    }

    public async Task<bool> PingAsync(CancellationToken cancellationToken)
    {
        var response = await _client.PingAsync<StringResponse>(ctx: cancellationToken);
        return response.Success;
    }

    private async Task<string> EnsureIndexAsync(ISearchSyncStrategy strategy, CancellationToken cancellationToken)
    {
        var index = IndexName(strategy);
        if (_ready.ContainsKey(index))
        {
            return index;
        }

        var exists = await _client.Indices.ExistsAsync<StringResponse>(index, ctx: cancellationToken);
        if (exists.HttpStatusCode == 404)
        {
            var properties = strategy.Fields.ToDictionary(f => f.Key, f => (object)new { type = FieldType(f.Value) });
            properties["id"] = new { type = "keyword" };
            var body = new
            {
                settings = new { number_of_shards = 1, number_of_replicas = _settings.NumberOfReplicas },
                mappings = new { dynamic = "strict", properties },
            };
            var created = await _client.Indices.CreateAsync<StringResponse>(index, PostData.String(JsonSerializer.Serialize(body, Json)), ctx: cancellationToken);
            // 400 resource_already_exists_exception: another replica created it meanwhile.
            if (!created.Success && !created.Body.Contains("resource_already_exists_exception", StringComparison.Ordinal))
            {
                Check(created, "create", index);
            }

            LogIndexCreated(_logger, index);
        }
        else
        {
            Check(exists, "exists", index);
        }

        _ready[index] = true;
        return index;
    }

    private static string FieldType(SearchFieldType type) => type switch
    {
        SearchFieldType.Keyword => "keyword",
        SearchFieldType.Text => "text",
        SearchFieldType.Date => "date",
        SearchFieldType.Boolean => "boolean",
        SearchFieldType.Number => "integer",
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    private static string EscapeQuery(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if ("+-=&|><!(){}[]^\"~*?:\\/ ".Contains(c, StringComparison.Ordinal))
            {
                builder.Append('\\');
            }

            builder.Append(c);
        }

        return builder.ToString();
    }

    private static void Check(StringResponse response, string action, string index)
    {
        if (!response.Success)
        {
            throw new InvalidOperationException($"OpenSearch {action} on {index} failed: HTTP {response.HttpStatusCode}.", response.OriginalException);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Created search index {Index}")]
    private static partial void LogIndexCreated(ILogger logger, string index);
}
