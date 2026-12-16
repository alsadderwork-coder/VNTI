using System.Text.Json;
using Vnti.Api.Common;
using Vnti.Infra.Services.Movement;

namespace Vnti.Api.Integration.Controllers;

public sealed record MovementFeed<T>(IReadOnlyList<T> Items);

/// <summary>Reads the JSON feeds that outside systems post to the Integration host.</summary>
internal static class FeedReader
{
    internal static readonly JsonSerializerOptions FeedJson = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    internal static async Task<IResult> MovementFeedAsync<T>(HttpContext http, SvcMovement svc, string rejectedAction, Func<IReadOnlyList<T>, CancellationToken, Task<IngestResult>> ingest, CancellationToken ct)
    {
        using var reader = new StreamReader(http.Request.Body);
        var body = await reader.ReadToEndAsync(ct);
        if (!svc.VerifySignature(http.Request.Headers[SvcMovement.SignatureHeader], body))
        {
            await AccessDenial.AuditAsync(http, rejectedAction, "signature missing, wrong or outside tolerance");
            return Results.Unauthorized();
        }

        var feed = JsonSerializer.Deserialize<MovementFeed<T>>(body, FeedJson);
        return feed?.Items is { Count: > 0 and <= 500 } items ? Results.Ok(await ingest(items, ct)) : Results.BadRequest();
    }
}
