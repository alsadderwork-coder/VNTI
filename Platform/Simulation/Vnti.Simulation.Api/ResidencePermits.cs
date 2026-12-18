using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Vnti.Simulation.Api;

/// <summary>What a home service asks the register (ADR-061). Mirrors ResidencePermitQuery.</summary>
public sealed record ResidencePermitQueryBody(string PermitNumber, string Nationality, DateOnly DateOfBirth, string Surname);

public sealed record ResidencePermitRecord(string Country, string PermitNumber, string Surname, string GivenNames, string Nationality, DateOnly DateOfBirth, DateOnly ValidUntil, bool Revoked, bool Seeded);

/// <summary>
/// ADR-061: a simulated residence permit register (immigration records) per member country. The home service checks
/// a permit a resident declares; the register answers valid, expired, revoked, mismatch or notFound with the expiry.
/// Synthetic permits are seeded for the demo travellers who are citizens of non-member countries: in each member
/// country, permit &lt;CC&gt;-RP-&lt;nn&gt; where nn is the traveller's demo number (demo10 Lina Khatibeh holds JO-RP-10),
/// valid for two years, and &lt;CC&gt;-RP-EXP is an expired permit of the same person. Permits added on /residence/&lt;cc&gt;
/// live in memory until the simulator restarts.
/// </summary>
public static class ResidencePermits
{
    private static readonly ConcurrentDictionary<string, ResidencePermitRecord> Records = new(StringComparer.OrdinalIgnoreCase);

    private static string Key(string country, string number) => $"{country.ToUpperInvariant()}|{number.Trim().ToUpperInvariant()}";

    /// <summary>Seeds the synthetic permits of every member country (idempotent).</summary>
    public static void Seed(DateOnly today)
    {
        var members = DemoSeeder.MemberOf.Values.Distinct(StringComparer.Ordinal).ToList();
        for (var i = 0; i < DemoSeeder.People.Length; i++)
        {
            var person = DemoSeeder.People[i];
            if (DemoSeeder.MemberOf.ContainsKey(person.Nationality))
            {
                continue;
            }

            var dob = DateOnly.ParseExact(person.Dob, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            foreach (var country in members)
            {
                var number = $"{country}-RP-{i + 1:D2}";
                Records.TryAdd(Key(country, number), new ResidencePermitRecord(country, number, person.Surname.ToUpperInvariant(), person.Given.ToUpperInvariant(), person.Nationality, dob, today.AddYears(2), false, true));
                if (person.Nationality == "SYR")
                {
                    var expired = $"{country}-RP-EXP";
                    Records.TryAdd(Key(country, expired), new ResidencePermitRecord(country, expired, person.Surname.ToUpperInvariant(), person.Given.ToUpperInvariant(), person.Nationality, dob, today.AddDays(-30), false, true));
                }
            }
        }
    }

    public static IResult Check(string country, ResidencePermitQueryBody query, SimulatorState state)
    {
        if (state.IsDown("residence-permits"))
        {
            return Results.StatusCode(503);
        }

        var reference = "rpc_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6));
        if (!Records.TryGetValue(Key(country, query.PermitNumber ?? string.Empty), out var permit))
        {
            return Results.Ok(new { result = "notFound", validUntil = (DateOnly?)null, reference });
        }

        var matches = string.Equals(permit.Surname, query.Surname?.Trim(), StringComparison.OrdinalIgnoreCase)
            && string.Equals(permit.Nationality, query.Nationality, StringComparison.OrdinalIgnoreCase)
            && permit.DateOfBirth == query.DateOfBirth;
        var result = !matches ? "mismatch"
            : permit.Revoked ? "revoked"
            : permit.ValidUntil < DateOnly.FromDateTime(DateTime.UtcNow) ? "expired"
            : "valid";
        return Results.Ok(new { result, validUntil = matches ? permit.ValidUntil : (DateOnly?)null, reference });
    }

    public static IResult List(string country)
    {
        var code = country.ToUpperInvariant();
        var rows = new StringBuilder();
        foreach (var p in Records.Values.Where(r => r.Country == code).OrderBy(r => r.PermitNumber, StringComparer.Ordinal))
        {
            var status = p.Revoked ? "revoked" : p.ValidUntil < DateOnly.FromDateTime(DateTime.UtcNow) ? "expired" : "valid";
            var revoke = p.Revoked ? "" : $"""<form method="post" action="/residence/{E(code.ToLowerInvariant())}/revoke" style="display:inline"><input type="hidden" name="number" value="{E(p.PermitNumber)}"><button class="secondary">Revoke</button></form>""";
            rows.Append(CultureInfo.InvariantCulture, $"<tr><td>{E(p.PermitNumber)}</td><td>{E(p.Surname)}, {E(p.GivenNames)}</td><td>{E(p.Nationality)}</td><td>{p.DateOfBirth:yyyy-MM-dd}</td><td>{p.ValidUntil:yyyy-MM-dd}</td><td>{status}{(p.Seeded ? " (seed)" : "")}</td><td>{revoke}</td></tr>");
        }

        return Results.Content(Html.Page($"Residence permit register, {SimUi.CountryName(code)}", $"""
            <p>Simulated immigration records of {E(SimUi.CountryName(code))} ({E(code)}). A traveller who is a citizen of a country that is not a member and lives here declares one of these permits on their profile; the home service checks it here (ADR-061).</p>
            <table><tr><th>Permit</th><th>Holder</th><th>Nationality</th><th>Date of birth</th><th>Valid until</th><th>Status</th><th></th></tr>{rows}</table>
            <h3>Add a permit</h3>
            <form method="post" action="/residence/{E(code.ToLowerInvariant())}">
              <label>Permit number <input name="number" required pattern="[A-Za-z0-9-]+" minlength="4" maxlength="30"></label>
              <label>Surname <input name="surname" required></label>
              <label>Given names <input name="given" required></label>
              <label>Nationality (ICAO alpha-3) <input name="nationality" required pattern="[A-Za-z]+" minlength="3" maxlength="3"></label>
              <label>Date of birth <input name="dob" type="date" required></label>
              <label>Valid until <input name="until" type="date" required></label>
              <button>Add</button>
            </form>
            <p class="note">Synthetic records only. Added permits live in memory until the simulator restarts.</p>
            """), "text/html");
    }

    public static IResult Add(string country, IFormCollection form)
    {
        var code = country.ToUpperInvariant();
        if (!DateOnly.TryParse(form["dob"], CultureInfo.InvariantCulture, out var dob) || !DateOnly.TryParse(form["until"], CultureInfo.InvariantCulture, out var until))
        {
            return Results.BadRequest(new { error = "dates are yyyy-MM-dd" });
        }

        var number = form["number"].ToString().Trim().ToUpperInvariant();
        var nationality = form["nationality"].ToString().Trim().ToUpperInvariant();
        if (number.Length is < 4 or > 30 || nationality.Length != 3)
        {
            return Results.BadRequest(new { error = "permit number 4 to 30 characters, nationality 3 letters" });
        }

        Records[Key(code, number)] = new ResidencePermitRecord(code, number, form["surname"].ToString().Trim().ToUpperInvariant(), form["given"].ToString().Trim().ToUpperInvariant(), nationality, dob, until, false, false);
        return Results.Redirect($"/residence/{Uri.EscapeDataString(code.ToLowerInvariant())}");
    }

    public static IResult Revoke(string country, string number)
    {
        var key = Key(country, number);
        if (Records.TryGetValue(key, out var permit))
        {
            Records[key] = permit with { Revoked = true };
        }

        return Results.Redirect($"/residence/{Uri.EscapeDataString(country.ToLowerInvariant())}");
    }

    private static string E(string value) => WebUtility.HtmlEncode(value);
}
