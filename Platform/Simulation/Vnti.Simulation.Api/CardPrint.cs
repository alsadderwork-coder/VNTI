using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Vnti.Simulation.Api;

/// <summary>What a home service sends to a card bureau (ADR-035). Mirrors CardPrintRequest; no photo, biometrics or answers.</summary>
public sealed record PrintOrderRequest(
    string CardNumber,
    int CardVersion,
    string HomeCountry,
    string GivenNames,
    string Surname,
    DateOnly DateOfBirth,
    string Nationality,
    string DocumentNumber,
    DateOnly? DocumentExpiresOn,
    DateTimeOffset ValidUntil,
    IReadOnlyList<PrintOrderDestination> Destinations,
    PrintOrderDelivery? Delivery = null);

/// <summary>ADR-082: where the traveller wants the card sent.</summary>
public sealed record PrintOrderDelivery(string AddressLine1, string? AddressLine2, string City, string? Region, string? PostalCode, string Country, string Phone);

public sealed record PrintOrderDestination(string Country, DateTimeOffset ValidUntil);

public sealed record PrintOrderRecord(string OrderId, string Country, PrintOrderRequest Request, DateTimeOffset ReceivedAt)
{
    public string Status { get; set; } = "submitted";

    public string? Detail { get; set; }
}

/// <summary>
/// A simulated card bureau (ADR-035). Home services submit orders and poll their status; an operator moves an order
/// through printed, dispatched and delivered (or failed) on /print/{id}, or with POST /print/v1/orders/{id}/complete.
/// The page shows the card as the bureau would print it: VNTI's own design, ID-1 size, photo placeholder.
/// </summary>
public static class CardPrint
{
    public static readonly ConcurrentDictionary<string, PrintOrderRecord> Orders = new(StringComparer.Ordinal);

    private static readonly string[] Steps = ["printed", "dispatched", "delivered", "failed"];

    public static IResult Submit(string country, PrintOrderRequest request, SimulatorState state)
    {
        if (state.IsDown("card-print"))
        {
            return Results.StatusCode(503);
        }

        var id = "prt_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
        Orders[id] = new PrintOrderRecord(id, country.ToUpperInvariant(), request, DateTimeOffset.UtcNow);
        return Results.Ok(new { orderId = id });
    }

    public static IResult Status(string id, SimulatorState state) => state.IsDown("card-print")
        ? Results.StatusCode(503)
        : Orders.TryGetValue(id, out var order) ? Results.Ok(new { status = order.Status, detail = order.Detail }) : Results.NotFound();

    public static IResult Complete(string id, string status)
    {
        if (!Orders.TryGetValue(id, out var order))
        {
            return Results.NotFound();
        }

        if (!Steps.Contains(status, StringComparer.Ordinal))
        {
            return Results.BadRequest(new { error = "status must be printed, dispatched, delivered or failed" });
        }

        order.Status = status;
        order.Detail = status switch
        {
            "failed" => "card stock fault; the bureau will not reprint without a new order",
            "dispatched" => $"courier reference SIM-{order.OrderId[4..12].ToUpperInvariant()}",
            _ => null,
        };
        return Results.Ok(new { status = order.Status, detail = order.Detail });
    }

    public static IResult List()
    {
        var rows = new StringBuilder();
        foreach (var order in Orders.Values.OrderByDescending(o => o.ReceivedAt))
        {
            rows.Append(CultureInfo.InvariantCulture, $"<tr><td><a href=\"/print/{order.OrderId}\">{order.OrderId}</a></td><td>{E(order.Country)}</td><td>{E(order.Request.CardNumber)} v{order.Request.CardVersion}</td><td>{E(order.Request.Surname)}</td><td>{E(order.Status)}</td><td>{order.ReceivedAt:yyyy-MM-dd HH:mm}</td></tr>");
        }

        return Results.Content(Html.Page("Card bureau orders", $"""
            <p>Physical card orders received from home services. Open an order to see the card and move it on.</p>
            <table><tr><th>Order</th><th>Home</th><th>Card</th><th>Surname</th><th>Status</th><th>Received (UTC)</th></tr>{rows}</table>
            """), "text/html");
    }

    public static IResult Page(string id)
    {
        if (!Orders.TryGetValue(id, out var order))
        {
            return Results.NotFound();
        }

        var r = order.Request;
        var destinations = new StringBuilder();
        foreach (var d in r.Destinations)
        {
            destinations.Append(CultureInfo.InvariantCulture, $"<tr><td>{E(SimUi.CountryName(d.Country))}</td><td>{d.ValidUntil.UtcDateTime:dd MMM yyyy}</td></tr>");
        }

        var detail = order.Detail is null ? "" : " (" + E(order.Detail) + ")";
        return Results.Content(Html.Page($"Card order {order.OrderId}", $"""
            {CardCss}
            <p>Home {E(order.Country)}, card {E(r.CardNumber)} version {r.CardVersion}. Status: <strong>{E(order.Status)}</strong>{detail}.</p>
            <p>Deliver to: <strong>{E(Address(r.Delivery))}</strong></p>
            <div class="cards">
              <div class="card front">
                <h3>VNTI PRE-CLEARANCE CARD</h3>
                <div class="photo">Photo printed by the bureau from the home record</div>
                <div class="fields">
                  <span>Nationality, with its flag</span>{E(r.Nationality)}
                  <span>Name as written in passport</span><strong>{E($"{r.GivenNames} {r.Surname}".Trim().ToUpperInvariant())}</strong>
                  <span>Valid until</span>{r.ValidUntil.UtcDateTime:dd MMM yyyy}
                </div>
                <div class="number">{E(r.CardNumber)}</div>
              </div>
              <div class="card back">
                <h3>APPROVED COUNTRIES</h3>
                <table><tr><th>Country</th><th>Valid until</th></tr>{destinations}</table>
                <p>Passport {E(Masked(r.DocumentNumber))}</p>
              </div>
            </div>
            <form method="post" action="/print/{order.OrderId}">
              <button name="status" value="printed">Mark printed</button>
              <button name="status" value="dispatched" class="secondary">Mark dispatched</button>
              <button name="status" value="delivered" class="secondary">Mark delivered</button>
              <button name="status" value="failed" class="secondary">Mark failed</button>
            </form>
            <p class="note">Synthetic: VNTI's own card design, no programme logo or artwork. <a href="/print">All orders</a></p>
            """), "text/html");
    }

    private const string CardCss = """
        <style>
          .cards { display: flex; gap: 1.5rem; flex-wrap: wrap; margin: 1rem 0; }
          .card { width: 85.6mm; height: 53.98mm; border-radius: 3.2mm; padding: 3mm 4mm; box-sizing: border-box; font-size: 7.5pt; position: relative; overflow: hidden; }
          .front { background: linear-gradient(135deg, #0f3d3e 0%, #1d6b5f 100%); color: #f8fafc; }
          .back { background: #f1f5f9; color: #0f172a; border: 1px solid #cbd5e1; }
          .card h3 { margin: 0 0 2mm; font-size: 9pt; letter-spacing: .04em; }
          .photo { position: absolute; left: 4mm; top: 12mm; width: 20mm; height: 25mm; border: 1px dashed #cbd5e1; display: flex; align-items: center; justify-content: center; text-align: center; font-size: 6pt; }
          .fields { position: absolute; left: 27mm; top: 11mm; right: 3mm; line-height: 1.35; }
          .fields span { opacity: .7; font-size: 6pt; display: block; }
          .number { position: absolute; left: 4mm; bottom: 3mm; font-family: ui-monospace, monospace; font-size: 9pt; letter-spacing: .08em; }
          .back table { font-size: 7pt; } .back td, .back th { padding: .5mm 1mm; }
        </style>
        """;

    private static string Address(PrintOrderDelivery? d) => d is null
        ? "no address in the order"
        : string.Join(", ", new[] { d.AddressLine1, d.AddressLine2, d.City, d.Region, d.PostalCode, d.Country, d.Phone }.Where(p => !string.IsNullOrEmpty(p)));

    /// <summary>As on the card in the app and the portal: the last three characters only.</summary>
    private static string Masked(string number) => number.Length <= 3 ? new string('*', number.Length) : new string('*', number.Length - 3) + number[^3..];

    private static string E(string value) => WebUtility.HtmlEncode(value);
}
