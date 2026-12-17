using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Vnti.Simulation.Api;

/// <summary>
/// Two simulated government consoles for demos: the national ETA or eVisa system (list linked authorisations, revoke or
/// suspend one) and the border and airline feeds (record a crossing, an airline event or a booking). Each action goes
/// through the same signed callback the API routes use, and the node's answer is shown in the console's log.
/// </summary>
internal static class ProviderConsoles
{
    private const string NationalBrand = "National ETA console";
    private const string BorderBrand = "Border operations console";
    private const string NationalAccent = "#0e7490";
    private const string BorderAccent = "#1d4ed8";

    private static readonly string[] AirlineEvents = ["CheckedIn", "Boarded", "Departed", "Arrived", "NoShow", "Cancelled"];

    public static void MapProviderConsoles(this WebApplication app, JsonSerializerOptions json)
    {
        app.MapGet("/national-console", (string? country, string? q, SimulatorState state, SimulatorOptions settings) =>
            Results.Content(NationalPage(Pick(country, settings), q, state, settings), "text/html"));

        app.MapPost("/national-console/{country}/revoke", async (string country, HttpRequest http, SimulatorState state, SimulatorOptions settings, IHttpClientFactory clients) =>
        {
            var form = await http.ReadFormAsync();
            var number = form["number"].ToString().Trim();
            var status = form["status"].ToString() == "suspended" ? "suspended" : "revoked";
            var reason = form["reason"].ToString().Trim();
            if (number.Length == 0)
            {
                return Results.Redirect($"/national-console?country={Uri.EscapeDataString(country)}");
            }

            var delivery = await NationalSystem.RevokeDeliveryAsync(country, number, new NationalRevokeRequest(reason.Length == 0 ? null : reason, status), state, settings, clients, json);
            ConsoleLog.Add("national", country, $"{status} {number}" + (reason.Length == 0 ? string.Empty : $": {reason}"), delivery);
            return Results.Redirect($"/national-console?country={Uri.EscapeDataString(country.ToUpperInvariant())}");
        }).DisableAntiforgery();

        app.MapGet("/border-console", (string? country, SimulatorState state, SimulatorOptions settings, TimeProvider time) =>
            Results.Content(BorderPage(Pick(country, settings), state, settings, time), "text/html"));

        app.MapPost("/border-console/{country}/{kind}", async (string country, string kind, HttpRequest http, SimulatorOptions settings, IHttpClientFactory clients) =>
        {
            var form = await http.ReadFormAsync();
            string F(string key) => form[key].ToString().Trim();
            var document = F("documentNumber");
            var issuing = F("issuingCountry").ToUpperInvariant();
            var zone = F("timeZone");
            Delivery delivery;
            string summary;
            switch (kind)
            {
                case "crossing":
                    var direction = F("direction") == "Exit" ? "Exit" : "Entry";
                    var reversal = F("reversal") == "on";
                    delivery = await MovementFeeds.CrossingDeliveryAsync(country, new CrossingRequest(document, issuing, direction, LocalTime(F("at"), zone), Blank(F("checkpoint")), Blank(F("eventId")), Blank(F("correctsEventId")), reversal, Blank(zone)), settings, clients, json);
                    summary = $"{(reversal ? "reversal of " : string.Empty)}{direction.ToLowerInvariant()} {issuing} {document} at {F("checkpoint")}" + (F("correctsEventId").Length > 0 ? $" (corrects {F("correctsEventId")})" : string.Empty);
                    break;
                case "airline":
                    var type = AirlineEvents.Contains(F("eventType")) ? F("eventType") : "Boarded";
                    delivery = await MovementFeeds.AirlineDeliveryAsync(country, new AirlineRequest(document, issuing, F("flight"), type, LocalTime(F("at"), zone)), settings, clients, json);
                    summary = $"airline {type} {F("flight")} for {issuing} {document}";
                    break;
                case "booking":
                    if (!DateOnly.TryParse(F("expectedArrival"), CultureInfo.InvariantCulture, out var arrival))
                    {
                        return Results.Redirect($"/border-console?country={Uri.EscapeDataString(country)}");
                    }

                    DateOnly? departure = DateOnly.TryParse(F("expectedDeparture"), CultureInfo.InvariantCulture, out var d) ? d : null;
                    delivery = await MovementFeeds.BookingDeliveryAsync(country, new BookingRequest(document, issuing, arrival, departure, Blank(F("flight"))), settings, clients, json);
                    summary = $"booking {issuing} {document} arriving {arrival:yyyy-MM-dd}" + (departure is null ? string.Empty : $", leaving {departure:yyyy-MM-dd}");
                    break;
                default:
                    return Results.NotFound();
            }

            ConsoleLog.Add("border", country, summary, delivery);
            return Results.Redirect($"/border-console?country={Uri.EscapeDataString(country.ToUpperInvariant())}");
        }).DisableAntiforgery();
    }

    private static string Pick(string? country, SimulatorOptions settings)
    {
        var known = Countries(settings);
        return country is not null && known.Contains(country.ToUpperInvariant()) ? country.ToUpperInvariant() : known.FirstOrDefault() ?? "JM";
    }

    private static List<string> Countries(SimulatorOptions settings) =>
        settings.Nodes.Keys.Concat(settings.Integrations.Keys).Select(k => k.ToUpperInvariant()).Distinct().Order(StringComparer.Ordinal).ToList();

    private static string Tabs(string path, string current, SimulatorOptions settings) =>
        "<div class=\"tabs\">" + string.Concat(Countries(settings).Select(c =>
            $"<a href=\"{path}?country={c}\" class=\"{(c == current ? "on" : string.Empty)}\">{SimUi.E(SimUi.CountryName(c))}</a>")) + "</div>";

    private static string? Blank(string value) => value.Length == 0 ? null : value;

    /// <summary>A datetime-local value read in the checkpoint's time zone; now when empty, UTC when the zone is unknown.</summary>
    private static DateTimeOffset? LocalTime(string value, string zone)
    {
        if (!DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            return null;
        }

        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(zone);
            return new DateTimeOffset(local, tz.GetUtcOffset(local));
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
        {
            return new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Utc));
        }
    }

    private static string NowIn(string zone, TimeProvider time)
    {
        var now = time.GetUtcNow();
        try
        {
            now = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(zone));
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
        }

        return now.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);
    }

    private static string Log(string console)
    {
        var rows = new StringBuilder();
        foreach (var entry in ConsoleLog.For(console))
        {
            var tone = entry.Status is >= 200 and < 300 ? "ok" : "bad";
            var status = entry.Status == 0 ? "no node configured" : $"HTTP {entry.Status}";
            rows.Append(CultureInfo.InvariantCulture, $"""
                <tr><td class="mono">{entry.At:HH:mm:ss}</td><td>{SimUi.E(entry.Country)}</td><td>{SimUi.E(entry.Summary)}</td><td><span class="pill {tone}">{status}</span></td>
                <td>{(entry.Body.Length == 0 ? string.Empty : $"<details><summary class=\"small\">Node answer</summary><pre class=\"mono small\">{SimUi.E(entry.Body)}</pre></details>")}</td></tr>
                """);
        }

        return rows.Length == 0
            ? "<div class=\"empty\">Nothing sent yet. Each action here is signed and sent to the country's node; its answer appears in this list.</div>"
            : $"<div class=\"tbl\"><table class=\"t\"><tr><th>UTC</th><th>Node</th><th>Sent</th><th>Answer</th><th></th></tr>{rows}</table></div>";
    }

    private static string NationalPage(string country, string? q, SimulatorState state, SimulatorOptions settings)
    {
        var prefix = country + "/";
        var records = state.NationalAuthorisations
            .Where(p => p.Key.StartsWith(prefix, StringComparison.Ordinal))
            .Select(p => p.Value)
            .Where(r => string.IsNullOrWhiteSpace(q) || r.AuthorisationNumber.Contains(q, StringComparison.OrdinalIgnoreCase) || r.DocumentNumber.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(r => r.ValidFrom)
            .ToList();
        var rows = new StringBuilder();
        foreach (var r in records)
        {
            var tone = r.Status switch { "revoked" => "bad", "suspended" => "warn", _ => "ok" };
            var action = r.Status is "revoked"
                ? "<span class=\"small muted\">No action</span>"
                : $"""
                    <form method="post" action="/national-console/{country}/revoke" class="act">
                      <input type="hidden" name="number" value="{SimUi.E(r.AuthorisationNumber)}">
                      <select name="status" class="in sm"><option value="revoked">Revoke</option><option value="suspended">Suspend</option></select>
                      <input name="reason" class="in sm" placeholder="Reason" required>
                      <button class="btn sm danger">Send</button>
                    </form>
                    """;
            rows.Append(CultureInfo.InvariantCulture, $"""
                <tr><td><div class="mono">{SimUi.E(r.AuthorisationNumber)}</div><div class="small muted">{SimUi.E(NationalSystem.Reference(country, r.AuthorisationNumber))} · rev {r.Revision}</div></td>
                <td><div>{SimUi.E(r.DocumentIssuingCountry)} {SimUi.E(r.DocumentNumber)}</div><div class="small muted">Nationality {SimUi.E(r.Nationality)}</div></td>
                <td>{SimUi.E(r.ProductCode)}</td><td>{r.ValidFrom:dd MMM yyyy} – {r.ValidUntil:dd MMM yyyy}</td>
                <td><span class="pill {tone}">{SimUi.E(r.Status)}</span></td><td>{action}</td></tr>
                """);
        }

        var table = records.Count == 0
            ? $"<div class=\"empty\">No linked authorisations from {SimUi.E(SimUi.CountryName(country))} yet. A node registers one here when it grants an application whose service links to the national ETA (ADR-033 R2).</div>"
            : $"<div class=\"tbl\"><table class=\"t\"><tr><th>Authorisation</th><th>Holder</th><th>Service</th><th>Validity</th><th>Status</th><th>Action</th></tr>{rows}</table></div>";

        var body = $$"""
            <style>.act { display: flex; gap: 6px; align-items: center; } .act .in { margin: 0; padding: 6px 8px; font-size: 13px; width: auto; } .act input.in { width: 140px; }
              .bar { display: flex; gap: 12px; align-items: end; justify-content: space-between; flex-wrap: wrap; margin-bottom: 14px; } .bar form { display: flex; gap: 8px; } .bar .in { margin: 0; width: 240px; }</style>
            <h1>National ETA and eVisa register</h1>
            <p class="lead">The simulated national system of each destination. It holds the authorisations VNTI linked to it; revoking or suspending one here sends a signed revocation to that country's node, which then acts on the VNTI authorisation.</p>
            {{Tabs("/national-console", country, settings)}}
            <div class="bar">
              <h2 style="margin:0">{{SimUi.E(SimUi.CountryName(country))}} · {{records.Count}} record(s)</h2>
              <form method="get" action="/national-console"><input type="hidden" name="country" value="{{country}}"><input class="in" name="q" value="{{SimUi.E(q)}}" placeholder="Authorisation or passport number"><button class="btn ghost">Search</button></form>
            </div>
            {{table}}
            <div class="grid g2" style="margin-top:22px">
              <div class="card">
                <h2>Revoke by number</h2>
                <p class="small muted">For an authorisation that is not in the list, for example to show how the node answers an unknown reference.</p>
                <form method="post" action="/national-console/{{country}}/revoke">
                  <label class="f">Authorisation number<input class="in mono" name="number" required></label>
                  <div class="row">
                    <label class="f">Action<select class="in" name="status"><option value="revoked">Revoke</option><option value="suspended">Suspend</option></select></label>
                    <label class="f">Reason<input class="in" name="reason" placeholder="Synthetic overstay record"></label>
                  </div>
                  <button class="btn danger">Send signed revocation</button>
                </form>
              </div>
              <div class="card"><h2>What the node answered</h2>{{Log("national")}}</div>
            </div>
            """;
        return SimUi.Page("National ETA console", NationalBrand + " (simulated)", NationalAccent, body);
    }

    private static string BorderPage(string country, SimulatorState state, SimulatorOptions settings, TimeProvider time)
    {
        var zone = SimUi.TimeZones.TryGetValue(country, out var z) ? z : "UTC";
        var now = NowIn(zone, time);
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var granted = state.BorderAuthorisations.Values
            .Where(r => r.ProductCode.StartsWith(country + "-", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(r => r.ValidFrom)
            .Take(25)
            .ToList();
        var known = new StringBuilder();
        foreach (var r in granted)
        {
            known.Append(CultureInfo.InvariantCulture, $"""
                <tr><td class="mono">{SimUi.E(r.AuthorisationNumber)}</td><td>{SimUi.E(r.DocumentIssuingCountry)} {SimUi.E(r.DocumentNumber)}</td><td>{SimUi.E(r.Nationality)}</td>
                <td><span class="pill {(r.Status == "Active" || r.Status == "active" ? "ok" : "warn")}">{SimUi.E(r.Status)}</span></td><td>{r.ValidUntil:dd MMM yyyy}</td>
                <td><button type="button" class="btn sm ghost" data-doc="{SimUi.E(r.DocumentNumber)}" data-iss="{SimUi.E(r.DocumentIssuingCountry)}">Use</button></td></tr>
                """);
        }

        var knownTable = granted.Count == 0
            ? $"<div class=\"empty\">No authorisations of {SimUi.E(SimUi.CountryName(country))} have reached the border system yet. A node sends each one here when it grants an application.</div>"
            : $"<div class=\"tbl\"><table class=\"t\"><tr><th>Authorisation</th><th>Passport</th><th>Nationality</th><th>Status</th><th>Valid until</th><th></th></tr>{known}</table></div>";
        var zones = string.Concat(SimUi.TimeZones.Values.Append("UTC").Distinct().Select(v => $"<option{(v == zone ? " selected" : string.Empty)}>{v}</option>"));
        var events = string.Concat(AirlineEvents.Select(e => $"<option{(e == "Boarded" ? " selected" : string.Empty)}>{e}</option>"));
        string Holder(string id) => $"""
            <div class="row">
              <label class="f">Passport number<input class="in mono doc" name="documentNumber" id="{id}-doc" required autocomplete="off"></label>
              <label class="f">Issuing country <span class="hint">(alpha-3)</span><input class="in mono iss" name="issuingCountry" maxlength="3" required placeholder="KEN"></label>
            </div>
            """;

        var body = $$"""
            <style>.card h2 { display: flex; justify-content: space-between; align-items: center; } .chk { display: flex; gap: 8px; align-items: center; font-size: 14px; margin: 4px 0 14px; }
              .stack { display: grid; gap: 18px; align-content: start; }</style>
            <h1>Border and airline feeds</h1>
            <p class="lead">The simulated border system, airline check-in feed and booking feed of each destination. What you record here is signed and sent to that country's node, which uses it for stay tracking, first-visit status and overstay findings.</p>
            {{Tabs("/border-console", country, settings)}}
            <div class="card" style="margin-bottom:18px"><h2>Authorisations at the {{SimUi.E(SimUi.CountryName(country))}} border <span class="small muted">press Use to fill the forms</span></h2>{{knownTable}}</div>
            <div class="grid g2">
              <form class="card" method="post" action="/border-console/{{country}}/crossing">
                <h2>Record a crossing <span class="pill">e-gate or desk</span></h2>
                {{Holder("x")}}
                <div class="row">
                  <label class="f">Direction<select class="in" name="direction"><option>Entry</option><option>Exit</option></select></label>
                  <label class="f">Checkpoint<input class="in" name="checkpoint" value="{{country}}-AIRPORT-1"></label>
                </div>
                <div class="row">
                  <label class="f">Local time<input class="in" type="datetime-local" name="at" value="{{now}}"></label>
                  <label class="f">Time zone<select class="in" name="timeZone">{{zones}}</select></label>
                </div>
                <details class="small" style="margin-bottom:12px"><summary>Correction or reversal</summary>
                  <div class="row" style="margin-top:10px">
                    <label class="f">Event id <span class="hint">(optional)</span><input class="in mono" name="eventId"></label>
                    <label class="f">Corrects event id<input class="in mono" name="correctsEventId"></label>
                  </div>
                  <label class="chk"><input type="checkbox" name="reversal"> This reverses the corrected event</label>
                </details>
                <button class="btn">Send crossing</button>
              </form>
              <div class="stack">
                <form class="card" method="post" action="/border-console/{{country}}/airline">
                  <h2>Airline event <span class="pill">carrier feed</span></h2>
                  {{Holder("a")}}
                  <div class="row">
                    <label class="f">Flight<input class="in mono" name="flight" value="SX{{Random.Shared.Next(100, 999)}}" required></label>
                    <label class="f">Event<select class="in" name="eventType">{{events}}</select></label>
                  </div>
                  <div class="row">
                    <label class="f">Local time<input class="in" type="datetime-local" name="at" value="{{now}}"></label>
                    <label class="f">Time zone<select class="in" name="timeZone">{{zones}}</select></label>
                  </div>
                  <button class="btn">Send airline event</button>
                </form>
                <form class="card" method="post" action="/border-console/{{country}}/booking">
                  <h2>Booking <span class="pill">reservation feed</span></h2>
                  {{Holder("b")}}
                  <div class="row">
                    <label class="f">Expected arrival<input class="in" type="date" name="expectedArrival" value="{{today.AddDays(7):yyyy-MM-dd}}" required></label>
                    <label class="f">Expected departure<input class="in" type="date" name="expectedDeparture" value="{{today.AddDays(14):yyyy-MM-dd}}"></label>
                  </div>
                  <label class="f">Inbound flight <span class="hint">(optional)</span><input class="in mono" name="flight"></label>
                  <button class="btn">Send booking</button>
                </form>
              </div>
            </div>
            <div class="card" style="margin-top:18px"><h2>What the node answered</h2>{{Log("border")}}</div>
            <script>
              document.querySelectorAll("[data-doc]").forEach(b => b.addEventListener("click", () => {
                document.querySelectorAll("input.doc").forEach(i => i.value = b.dataset.doc);
                document.querySelectorAll("input.iss").forEach(i => i.value = b.dataset.iss);
                document.getElementById("x-doc").scrollIntoView({ behavior: "smooth", block: "center" });
              }));
            </script>
            """;
        return SimUi.Page("Border console", BorderBrand + " (simulated)", BorderAccent, body);
    }
}
