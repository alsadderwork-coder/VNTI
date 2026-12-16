using Microsoft.AspNetCore.Http;
using NHibernate;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.Services.Search;

namespace Vnti.Api.Common.Controllers;

/// <summary>Paged OpenSearch results and reindexing shared by the node and home search controllers (ADR-045).</summary>
public static class SearchResponses
{
    public static async Task<IResult> SearchAsync(SvcSearchIndex index, ISearchSyncStrategy strategy, string? text, Dictionary<string, string> filters, string sortField, int? page, int? size, HttpResponse response, CancellationToken ct)
    {
        if (!index.Enabled)
        {
            return Results.NotFound();
        }

        var result = await index.SearchAsync(strategy, text, filters, sortField, Math.Max(1, page ?? 1), Math.Clamp(size ?? 50, 1, 200), ct);
        response.Headers["X-Total-Count"] = result.Total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Results.Ok(result.Items);
    }

    public static async Task<IResult> ReindexAsync(SvcSearchIndex index, SvcSearchSeeder seeder, ISessionFactory sessions, StoreKind store, CancellationToken ct) =>
        index.Enabled ? Results.Ok(await seeder.ReindexAsync(sessions, store, ct)) : Results.NotFound();

    public static Dictionary<string, string> Filters(params (string Field, string? Value)[] values) =>
        values.Where(v => !string.IsNullOrWhiteSpace(v.Value)).ToDictionary(v => v.Field, v => v.Value!, StringComparer.Ordinal);
}
