using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NHibernate;
using Vnti.Api.Common.Federation;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Search;
using Vnti.Infra.Services.Search.Strategies;

namespace Vnti.Api.Common;

/// <summary>
/// Search over the country's own OpenSearch indices (ADR-045). Answers 404 when OpenSearch:IsEnabled is false, so
/// clients fall back to the PostgreSQL lists. Only fields the strategies index can be searched or filtered.
/// </summary>
public static class SearchEndpoints
{
    public static void MapCaseSearch(this RouteGroupBuilder group)
    {
        group.MapGet("/search/cases", (string? q, string? status, string? productCode, int? page, int? size, HttpResponse response, SvcSearchIndex index, SearchSyncStrategyResolver strategies, CancellationToken ct) =>
            SearchAsync(index, strategies.All.OfType<CaseSearchStrategy>().Single(), q, Filters(("status", status), ("productCode", productCode)), "receivedAt", page, size, response, ct))
            .RequirePermission(Permissions.ApplicationsRead);
        group.MapGet("/search/authorisations", (string? q, string? status, string? productCode, int? page, int? size, HttpResponse response, SvcSearchIndex index, SearchSyncStrategyResolver strategies, CancellationToken ct) =>
            SearchAsync(index, strategies.All.OfType<AuthorisationSearchStrategy>().Single(), q, Filters(("status", status), ("productCode", productCode)), "issuedAt", page, size, response, ct))
            .RequirePermission(Permissions.ApplicationsRead);
        group.MapPost("/search/reindex", (SvcSearchIndex index, SvcSearchSeeder seeder, ISessionFactory sessions, CancellationToken ct) =>
            ReindexAsync(index, seeder, sessions, StoreKind.Node, ct))
            .RequirePermission(Permissions.SettingsManage);
    }

    /// <summary>Home: profiles live in the vault; rebuilding is a platform administration task.</summary>
    public static void MapProfileReindex(this RouteGroupBuilder group)
    {
        group.MapPost("/search/reindex", (SvcSearchIndex index, SvcSearchSeeder seeder, [FromKeyedServices(MessageDispatcher.VaultStoreKey)] ISessionFactory vault, CancellationToken ct) =>
            ReindexAsync(index, seeder, vault, StoreKind.Vault, ct))
            .RequirePermission(Permissions.SettingsManage);
    }

    private static async Task<IResult> SearchAsync(SvcSearchIndex index, ISearchSyncStrategy strategy, string? text, Dictionary<string, string> filters, string sortField, int? page, int? size, HttpResponse response, CancellationToken ct)
    {
        if (!index.Enabled)
        {
            return Results.NotFound();
        }

        var result = await index.SearchAsync(strategy, text, filters, sortField, Math.Max(1, page ?? 1), Math.Clamp(size ?? 50, 1, 200), ct);
        response.Headers["X-Total-Count"] = result.Total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Results.Ok(result.Items);
    }

    private static async Task<IResult> ReindexAsync(SvcSearchIndex index, SvcSearchSeeder seeder, ISessionFactory sessions, StoreKind store, CancellationToken ct) =>
        index.Enabled ? Results.Ok(await seeder.ReindexAsync(sessions, store, ct)) : Results.NotFound();

    private static Dictionary<string, string> Filters(params (string Field, string? Value)[] values) =>
        values.Where(v => !string.IsNullOrWhiteSpace(v.Value)).ToDictionary(v => v.Field, v => v.Value!, StringComparer.Ordinal);
}
