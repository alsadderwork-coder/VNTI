using System.Globalization;
using System.Text;

namespace Vnti.Simulation.Api;

/// <summary>
/// The Checks page (/checks): watchlists and stolen documents behind the simulated screening and SLTD services, one tab per
/// simulated country. The UN list and the SLTD are shared by every country; the national watchlist, the service switches
/// and the query log are per country. Synthetic records only. A JSON API under /checks/v1 does the same for scripts and tests.
/// </summary>
public static class ChecksEndpoints
{
    public sealed record WatchInput(string? Country, string? Surname, string? GivenNames, DateOnly? DateOfBirth, string? Nationality, string? Decision, string? Reason);

    public sealed record StolenInput(string? IssuingCountry, string? Number, string? Status, DateOnly? ReportedOn, string? ReportedBy);

    public static void MapChecks(this WebApplication app)
    {
        app.MapGet("/checks", async (string? country, SimulatorOptions settings, ChecksState checks, IChecksStore store, CancellationToken ct) =>
            Results.Content(await PageAsync(Pick(country, settings), settings, checks, store, ct), "text/html"));

        app.MapPost("/checks/{country}/watch", async (string country, HttpRequest http, IChecksStore store, TimeProvider time, CancellationToken ct) =>
        {
            var form = await http.ReadFormAsync(ct);
            var input = new WatchInput(
                form["scope"] == "un" ? null : country, form["surname"], Blank(form["givenNames"]), DateOnly.TryParse(form["dateOfBirth"], CultureInfo.InvariantCulture, out var dob) ? dob : null,
                Blank(form["nationality"]), form["decision"], form["reason"]);
            await TryAddWatchAsync(input, store, time, ct);
            return Results.Redirect($"/checks?country={Uri.EscapeDataString(country.ToUpperInvariant())}");
        }).DisableAntiforgery();

        app.MapPost("/checks/{country}/stolen", async (string country, HttpRequest http, IChecksStore store, TimeProvider time, CancellationToken ct) =>
        {
            var form = await http.ReadFormAsync(ct);
            var input = new StolenInput(form["issuingCountry"], form["number"], form["status"], DateOnly.TryParse(form["reportedOn"], CultureInfo.InvariantCulture, out var on) ? on : null, country);
            await TryAddStolenAsync(input, store, time, ct);
            return Results.Redirect($"/checks?country={Uri.EscapeDataString(country.ToUpperInvariant())}");
        }).DisableAntiforgery();

        app.MapPost("/checks/{country}/remove", async (string country, HttpRequest http, IChecksStore store, CancellationToken ct) =>
        {
            var form = await http.ReadFormAsync(ct);
            if (Guid.TryParse(form["id"], out var id))
            {
                await (form["kind"] == "stolen" ? store.DeleteStolenAsync(id, ct) : store.DeleteWatchAsync(id, ct));
            }

            return Results.Redirect($"/checks?country={Uri.EscapeDataString(country.ToUpperInvariant())}");
        }).DisableAntiforgery();

        app.MapPost("/checks/{country}/toggle", async (string country, HttpRequest http, ChecksState checks) =>
        {
            var form = await http.ReadFormAsync();
            var service = form["service"] == ChecksState.Sltd ? ChecksState.Sltd : ChecksState.Screening;
            checks.Toggle(country.ToUpperInvariant(), service);
            return Results.Redirect($"/checks?country={Uri.EscapeDataString(country.ToUpperInvariant())}");
        }).DisableAntiforgery();

        // JSON API (scripts and tests).
        app.MapPost("/checks/v1/watchlist", async (WatchInput input, IChecksStore store, TimeProvider time, CancellationToken ct) =>
            await TryAddWatchAsync(input, store, time, ct) is { } entry ? Results.Ok(entry) : Results.BadRequest(new { error = "surname, decision (match or review) and reason are required; country is two letters or empty for the UN list" }));
        app.MapPost("/checks/v1/stolen-documents", async (StolenInput input, IChecksStore store, TimeProvider time, CancellationToken ct) =>
            await TryAddStolenAsync(input, store, time, ct) is { } document ? Results.Ok(document) : Results.BadRequest(new { error = "issuingCountry (three letters), number and reportedBy (two letters) are required; status is stolen or lost" }));
        app.MapGet("/checks/v1/watchlist", async (IChecksStore store, CancellationToken ct) => Results.Ok(await store.WatchAsync(ct)));
        app.MapGet("/checks/v1/stolen-documents", async (IChecksStore store, CancellationToken ct) => Results.Ok(await store.StolenAsync(ct)));
        app.MapDelete("/checks/v1/watchlist/{id:guid}", async (Guid id, IChecksStore store, CancellationToken ct) =>
        {
            await store.DeleteWatchAsync(id, ct);
            return Results.NoContent();
        });
        app.MapDelete("/checks/v1/stolen-documents/{id:guid}", async (Guid id, IChecksStore store, CancellationToken ct) =>
        {
            await store.DeleteStolenAsync(id, ct);
            return Results.NoContent();
        });
        app.MapGet("/checks/v1/log", (string? country, ChecksState checks) => Results.Ok(checks.LogFor(country?.ToUpperInvariant())));
        app.MapPost("/checks/v1/{country}/{service}/toggle", (string country, string service, ChecksState checks) =>
            service is ChecksState.Screening or ChecksState.Sltd && country.Length == 2
                ? Results.Ok(new { country = country.ToUpperInvariant(), service, down = checks.Toggle(country.ToUpperInvariant(), service) })
                : Results.BadRequest());
    }

    public static async Task<WatchEntry?> TryAddWatchAsync(WatchInput input, IChecksStore store, TimeProvider time, CancellationToken ct)
    {
        var surname = input.Surname?.Trim() ?? string.Empty;
        var decision = input.Decision?.Trim().ToLowerInvariant();
        var reason = input.Reason?.Trim() ?? string.Empty;
        var country = input.Country?.Trim().ToUpperInvariant();
        if (surname.Length is 0 or > 100 || decision is not (CheckLists.Match or CheckLists.Review) || reason.Length is 0 or > 200
            || (country is { Length: > 0 } && (country.Length != 2 || !country.All(char.IsAsciiLetterUpper))))
        {
            return null;
        }

        var entry = new WatchEntry(
            Guid.CreateVersion7(), country is { Length: 2 } ? country : null, country is { Length: 2 } ? CheckLists.National : CheckLists.Un, surname,
            input.GivenNames?.Trim() is { Length: > 0 } given ? given : null, input.DateOfBirth, input.Nationality?.Trim().ToUpperInvariant() is { Length: 3 } nationality ? nationality : null,
            decision, reason, time.GetUtcNow());
        await store.AddWatchAsync(entry, ct);
        return entry;
    }

    public static async Task<StolenDocument?> TryAddStolenAsync(StolenInput input, IChecksStore store, TimeProvider time, CancellationToken ct)
    {
        var issuer = input.IssuingCountry?.Trim().ToUpperInvariant() ?? string.Empty;
        var number = CheckLists.DocumentKey(input.Number);
        var by = input.ReportedBy?.Trim().ToUpperInvariant() ?? string.Empty;
        var status = input.Status?.Trim().ToLowerInvariant() is "lost" ? "lost" : "stolen";
        if (issuer.Length != 3 || !issuer.All(char.IsAsciiLetterUpper) || number.Length is 0 or > 20 || by.Length != 2 || !by.All(char.IsAsciiLetterUpper))
        {
            return null;
        }

        var document = new StolenDocument(Guid.CreateVersion7(), issuer, number, status, input.ReportedOn ?? DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime), by, time.GetUtcNow());
        await store.AddStolenAsync(document, ct);
        return document;
    }

    private static async Task<string> PageAsync(string country, SimulatorOptions settings, ChecksState checks, IChecksStore store, CancellationToken ct)
    {
        var watch = await store.WatchAsync(ct);
        var stolen = await store.StolenAsync(ct);
        var name = SimUi.E(SimUi.CountryName(country));
        var national = watch.Where(e => string.Equals(e.Country, country, StringComparison.OrdinalIgnoreCase)).ToList();
        var un = watch.Where(e => e.Country is null).ToList();

        string Switch(string service, string label)
        {
            var down = checks.IsDown(country, service);
            return $"""
                <form method="post" action="/checks/{country}/toggle" class="sw"><input type="hidden" name="service" value="{service}">
                  <span>{label}</span><span class="pill {(down ? "bad" : "ok")}">{(down ? "Down" : "Up")}</span>
                  <button class="btn sm ghost">{(down ? "Bring up" : "Take down")}</button></form>
                """;
        }

        string Remove(Guid id, string kind) =>
            $"""<form method="post" action="/checks/{country}/remove"><input type="hidden" name="id" value="{id}"><input type="hidden" name="kind" value="{kind}"><button class="btn sm danger">Remove</button></form>""";

        string WatchRows(IReadOnlyList<WatchEntry> entries)
        {
            if (entries.Count == 0)
            {
                return "<div class=\"empty\">No entries yet.</div>";
            }

            var rows = new StringBuilder();
            foreach (var e in entries)
            {
                rows.Append(CultureInfo.InvariantCulture, $"""
                    <tr><td><strong>{SimUi.E(e.Surname)}</strong> {SimUi.E(e.GivenNames ?? "(any given name)")}</td>
                    <td>{(e.DateOfBirth is { } d ? d.ToString("dd MMM yyyy", CultureInfo.InvariantCulture) : "<span class=\"muted\">any</span>")}</td><td>{SimUi.E(e.Nationality ?? "")}</td>
                    <td><span class="pill {(e.Decision == CheckLists.Match ? "bad" : "warn")}">{(e.Decision == CheckLists.Match ? "Match" : "Review")}</span></td>
                    <td class="small">{SimUi.E(e.Reason)}</td><td>{Remove(e.Id, "watch")}</td></tr>
                    """);
            }

            return $"<div class=\"tbl\"><table class=\"t\"><tr><th>Name</th><th>Date of birth</th><th>Nationality</th><th>Result</th><th>Reason</th><th></th></tr>{rows}</table></div>";
        }

        string WatchForm(string scope) => $"""
            <form method="post" action="/checks/{country}/watch" class="add"><input type="hidden" name="scope" value="{scope}">
              <input class="in" name="surname" placeholder="Surname" required maxlength="100">
              <input class="in" name="givenNames" placeholder="Given names (blank: any)" maxlength="100">
              <input class="in" name="dateOfBirth" type="date" title="Date of birth (blank: any)">
              <input class="in" name="nationality" placeholder="Nationality (JOR)" maxlength="3">
              <select class="in" name="decision"><option value="match">Match</option><option value="review">Review (possible match)</option></select>
              <input class="in" name="reason" placeholder="Reason" required maxlength="200">
              <button class="btn sm">Add</button></form>
            """;

        var stolenRows = new StringBuilder();
        foreach (var d in stolen)
        {
            stolenRows.Append(CultureInfo.InvariantCulture, $"""
                <tr><td class="mono">{SimUi.E(d.Number)}</td><td>{SimUi.E(d.IssuingCountry)}</td><td><span class="pill bad">{SimUi.E(d.Status)}</span></td>
                <td>{d.ReportedOn:dd MMM yyyy}</td><td>{SimUi.E(SimUi.CountryName(d.ReportedBy))} NCB</td><td>{Remove(d.Id, "stolen")}</td></tr>
                """);
        }

        var stolenTable = stolen.Count == 0
            ? "<div class=\"empty\">No documents reported. A passport number starting with LOST is still reported stolen.</div>"
            : $"<div class=\"tbl\"><table class=\"t\"><tr><th>Number</th><th>Issuer</th><th>Status</th><th>Reported</th><th>By</th><th></th></tr>{stolenRows}</table></div>";

        var log = checks.LogFor(country);
        var logRows = new StringBuilder();
        foreach (var entry in log.Take(50))
        {
            var tone = entry.Result.StartsWith("clear", StringComparison.Ordinal) ? "ok" : entry.Result == "unavailable" ? "warn" : "bad";
            logRows.Append(CultureInfo.InvariantCulture, $"""
                <tr><td class="mono">{entry.At:HH:mm:ss}</td><td>{(entry.Service == ChecksState.Sltd ? "SLTD" : "Screening")}</td><td>{SimUi.E(entry.Subject)}</td>
                <td><span class="pill {tone}">{SimUi.E(entry.Result)}</span></td><td class="mono small">{SimUi.E(entry.Reference)}</td></tr>
                """);
        }

        var logTable = log.Count == 0
            ? $"<div class=\"empty\">No queries from {name} since the simulators started.</div>"
            : $"<div class=\"tbl\"><table class=\"t\"><tr><th>Time (UTC)</th><th>Service</th><th>Subject</th><th>Result</th><th>Reference</th></tr>{logRows}</table></div>";

        var body = $$"""
            <style>.sw { display: flex; gap: 10px; align-items: center; } .sw span:first-child { min-width: 170px; font-weight: 600; }
              .add { display: grid; grid-template-columns: repeat(auto-fill, minmax(170px, 1fr)); gap: 8px; margin-top: 12px; } .add .in { margin: 0; }
              section.card { margin-bottom: 18px; } section.card h2 { margin-top: 0; } .t form { margin: 0; }</style>
            <h1>Watchlists and stolen documents</h1>
            <p class="lead">What the simulated screening and SLTD services answer. The UN list and the stolen document database are shared, as the real ones are; each country's national watchlist hits only in that country. Synthetic entries only.</p>
            {{Tabs(country, settings)}}
            <section class="card"><h2>{{name}}: services</h2>
              <div class="grid">{{Switch(ChecksState.Screening, "Watchlist screening")}}{{Switch(ChecksState.Sltd, "SLTD through the NCB")}}</div>
              <p class="small muted">Down: the node records the check as unavailable and the case goes to an officer. The switches on the Outages page take a service down for every country.</p></section>
            <section class="card"><h2>{{name}}: national watchlist · {{national.Count}}</h2>{{WatchRows(national)}}{{WatchForm("national")}}</section>
            <section class="card"><h2>UN sanctions list (shared) · {{un.Count}}</h2>{{WatchRows(un)}}{{WatchForm("un")}}</section>
            <section class="card"><h2>Stolen and lost documents (SLTD, shared) · {{stolen.Count}}</h2>{{stolenTable}}
              <form method="post" action="/checks/{{country}}/stolen" class="add">
                <input class="in" name="number" placeholder="Document number" required maxlength="20">
                <input class="in" name="issuingCountry" placeholder="Issuing country (JOR)" required minlength="3" maxlength="3">
                <select class="in" name="status"><option value="stolen">Stolen</option><option value="lost">Lost</option></select>
                <input class="in" name="reportedOn" type="date" title="Reported on">
                <button class="btn sm">Report through {{name}}'s NCB</button></form></section>
            <section class="card"><h2>Queries from {{name}}</h2>{{logTable}}</section>
            """;
        return SimUi.Page("Checks", "Watchlists and SLTD", "#7c2d12", body);
    }

    private static string Pick(string? country, SimulatorOptions settings)
    {
        var known = Countries(settings);
        return country is not null && known.Contains(country.ToUpperInvariant()) ? country.ToUpperInvariant() : known.FirstOrDefault() ?? "JM";
    }

    private static List<string> Countries(SimulatorOptions settings) =>
        settings.Nodes.Keys.Concat(settings.Integrations.Keys).Select(k => k.ToUpperInvariant()).Distinct().Order(StringComparer.Ordinal).ToList();

    private static string Tabs(string current, SimulatorOptions settings) =>
        "<div class=\"tabs\">" + string.Concat(Countries(settings).Select(c =>
            $"<a href=\"/checks?country={c}\" class=\"{(c == current ? "on" : string.Empty)}\">{SimUi.E(SimUi.CountryName(c))}</a>")) + "</div>";

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
