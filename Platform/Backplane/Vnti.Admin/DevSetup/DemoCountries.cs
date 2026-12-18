using Vnti.Core.Services.Payments;

namespace Vnti.Admin.DevSetup;

/// <summary>A demo member country of the local stack (ADR-033 D1).</summary>
/// <param name="Code">Deployment country code (ISO 3166-1 alpha-2).</param>
/// <param name="Name">Country name.</param>
/// <param name="Nationality">ICAO Doc 9303 code on the country's passports (equal to ISO 3166-1 alpha-3 for these countries).</param>
/// <param name="Currency">ISO 4217 currency of the country's products.</param>
/// <param name="Participation">full or lanesOnly (ADR-028).</param>
/// <param name="LaneRecognition">Members whose lane credentials it admits to its own lanes (ADR-033 R5). Synthetic.</param>
/// <param name="TimeZone">IANA time zone of the country's border events.</param>
/// <param name="DefaultStack">Runs in the default local stack (the Caribbean countries and Jordan); the others run with the compose profile "africa".</param>
public sealed record DemoCountry(string Code, string Name, string Nationality, string Currency, string Participation, IReadOnlyList<string> LaneRecognition, string TimeZone, bool DefaultStack);

/// <summary>
/// The demo member countries (Ahmad 15 Dec 2026: start with the Caribbean; 17 Dec: add Jordan; 18 Dec: add the ten African initial markets). Only the names, the codes and the
/// currencies are real. Participation, lane recognition, fees, legal instruments, authorities and products are
/// synthetic and say so: no statement here describes any government's actual position or law.
/// </summary>
public static class DemoCountries
{
    public static readonly IReadOnlyList<DemoCountry> All =
    [
        new("JM", "Jamaica", "JAM", "JMD", "full", ["TT", "BB"], "America/Jamaica", DefaultStack: true),
        new("TT", "Trinidad and Tobago", "TTO", "TTD", "full", ["JM", "BB"], "America/Port_of_Spain", DefaultStack: true),
        new("BB", "Barbados", "BRB", "BBD", "full", ["JM", "TT"], "America/Barbados", DefaultStack: true),
        new("GY", "Guyana", "GUY", "GYD", "full", [], "America/Guyana", DefaultStack: true),
        new("BS", "Bahamas", "BHS", "BSD", "full", [], "America/Nassau", DefaultStack: true),
        new("HT", "Haiti", "HTI", "HTG", "full", [], "America/Port-au-Prince", DefaultStack: true),
        new("SR", "Suriname", "SUR", "SRD", "full", [], "America/Paramaribo", DefaultStack: true),
        new("BZ", "Belize", "BLZ", "BZD", "full", [], "America/Belize", DefaultStack: true),
        // Ahmad 17 Dec 2026: Jordan joins as a simulated member country (ADR-050), with a civil register page in the
        // simulators so a real Jordanian passport can be checked end to end on his own stack. Synthetic like the rest.
        new("JO", "Jordan", "JOR", "JOD", "full", [], "Asia/Amman", DefaultStack: true),
        // Ahmad 18 Dec 2026: the ten African initial markets join as simulated members, started with the compose profile
        // "africa" (his card: Caribbean and Jordan by default). Synthetic like the rest; only names, codes and currencies are real.
        new("KE", "Kenya", "KEN", "KES", "full", [], "Africa/Nairobi", DefaultStack: false),
        new("RW", "Rwanda", "RWA", "RWF", "full", [], "Africa/Kigali", DefaultStack: false),
        new("UG", "Uganda", "UGA", "UGX", "full", [], "Africa/Kampala", DefaultStack: false),
        new("GH", "Ghana", "GHA", "GHS", "full", [], "Africa/Accra", DefaultStack: false),
        new("NG", "Nigeria", "NGA", "NGN", "full", [], "Africa/Lagos", DefaultStack: false),
        new("SN", "Senegal", "SEN", "XOF", "full", [], "Africa/Dakar", DefaultStack: false),
        new("CI", "Côte d'Ivoire", "CIV", "XOF", "full", [], "Africa/Abidjan", DefaultStack: false),
        new("AO", "Angola", "AGO", "AOA", "full", [], "Africa/Luanda", DefaultStack: false),
        new("ZM", "Zambia", "ZMB", "ZMW", "full", [], "Africa/Lusaka", DefaultStack: false),
        new("ZA", "South Africa", "ZAF", "ZAR", "full", [], "Africa/Johannesburg", DefaultStack: false),
    ];

    public static IReadOnlyList<string> DefaultCodes => [.. All.Where(c => c.DefaultStack).Select(c => c.Code)];

    public static IReadOnlyList<string> AllCodes => [.. All.Select(c => c.Code)];

    public static DemoCountry? Find(string code) => All.FirstOrDefault(c => string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Synthetic operator platform fee per country (ADR-032 A4), in the country's currency, tax included. The
    /// amounts are placeholders, not a price list; JM and TT keep the values the tests were written against.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, PlatformFee> PlatformFees = new Dictionary<string, PlatformFee>(StringComparer.OrdinalIgnoreCase)
    {
        ["JM"] = new("JM", "JMD", 20, 30, "VNTI service fee", "VNTI-PLT-JM", 15, "pilot-1"),
        ["TT"] = new("TT", "TTD", 15, null, "VNTI service fee", "VNTI-PLT-TT", 5, "pilot-1"),
        ["BB"] = new("BB", "BBD", 10, null, "VNTI service fee", "VNTI-PLT-BB", 0, "pilot-1"),
        ["GY"] = new("GY", "GYD", 20, null, "VNTI service fee", "VNTI-PLT-GY", 0, "pilot-1"),
        ["BS"] = new("BS", "BSD", 10, null, "VNTI service fee", "VNTI-PLT-BS", 0, "pilot-1"),
        ["HT"] = new("HT", "HTG", 20, null, "VNTI service fee", "VNTI-PLT-HT", 0, "pilot-1"),
        ["SR"] = new("SR", "SRD", 20, null, "VNTI service fee", "VNTI-PLT-SR", 0, "pilot-1"),
        ["BZ"] = new("BZ", "BZD", 10, null, "VNTI service fee", "VNTI-PLT-BZ", 0, "pilot-1"),
        ["JO"] = new("JO", "JOD", 5, null, "VNTI service fee", "VNTI-PLT-JO", 0, "pilot-1"),
        ["KE"] = new("KE", "KES", 500, null, "VNTI service fee", "VNTI-PLT-KE", 0, "pilot-1"),
        ["RW"] = new("RW", "RWF", 5000, null, "VNTI service fee", "VNTI-PLT-RW", 0, "pilot-1"),
        ["UG"] = new("UG", "UGX", 15000, null, "VNTI service fee", "VNTI-PLT-UG", 0, "pilot-1"),
        ["GH"] = new("GH", "GHS", 50, null, "VNTI service fee", "VNTI-PLT-GH", 0, "pilot-1"),
        ["NG"] = new("NG", "NGN", 5000, null, "VNTI service fee", "VNTI-PLT-NG", 0, "pilot-1"),
        ["SN"] = new("SN", "XOF", 2500, null, "VNTI service fee", "VNTI-PLT-SN", 0, "pilot-1"),
        ["CI"] = new("CI", "XOF", 2500, null, "VNTI service fee", "VNTI-PLT-CI", 0, "pilot-1"),
        ["AO"] = new("AO", "AOA", 3000, null, "VNTI service fee", "VNTI-PLT-AO", 0, "pilot-1"),
        ["ZM"] = new("ZM", "ZMW", 100, null, "VNTI service fee", "VNTI-PLT-ZM", 0, "pilot-1"),
        ["ZA"] = new("ZA", "ZAR", 60, null, "VNTI service fee", "VNTI-PLT-ZA", 0, "pilot-1"),
    };

    /// <summary>
    /// The node's legal-basis register (ADR-033 R3, A74) as configuration keys: synthetic citations, one data
    /// exchange instrument per other member in <paramref name="members"/>. Real deployments take these from counsel.
    /// </summary>
    public static IReadOnlyList<KeyValuePair<string, string>> LegalBasisSettings(string country, IEnumerable<string> members)
    {
        var code = country.ToUpperInvariant();
        var settings = new List<KeyValuePair<string, string>>
        {
            new("Node:LegalBasis:Enrolment", $"SYNTHETIC {code} enrolment instrument (development only)"),
            new("Node:LegalBasis:Retention", $"SYNTHETIC {code} retention instrument (development only)"),
            new("Node:LegalBasis:CrossBorderTransfer", $"SYNTHETIC {code} cross-border transfer instrument (development only)"),
        };
        foreach (var other in members.Select(m => m.ToUpperInvariant()).Where(m => m != code).Distinct().Order(StringComparer.Ordinal))
        {
            settings.Add(new($"Node:LegalBasis:Exchange:{other}", $"SYNTHETIC {code}-{other} data exchange arrangement (development only)"));
            settings.Add(new($"Node:LegalBasis:TripReconfirmation:{other}", $"SYNTHETIC {code}-{other} pre-travel reconfirmation arrangement (development only)"));
        }

        return settings;
    }

    /// <summary>The node's programme (ADR-028, ADR-033 R5) as configuration keys.</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> ProgrammeSettings(string country, IEnumerable<string> members)
    {
        var demo = Find(country);
        var present = members.Select(m => m.ToUpperInvariant()).ToHashSet(StringComparer.Ordinal);
        var settings = new List<KeyValuePair<string, string>>
        {
            new("Node:Programme:NationalityCode", demo?.Nationality ?? $"X{country.ToUpperInvariant()}"),
        };
        if (demo is null)
        {
            return settings;
        }

        settings.Add(new("Node:Programme:Participation", demo.Participation));
        settings.Add(new("Node:Programme:HomeAttestation", "true"));
        settings.Add(new("Node:Programme:FastTrackLanes", $"Synthetic fast-track lanes at {demo.Name} international airports (demo only)"));
        var index = 0;
        foreach (var recognised in demo.LaneRecognition.Where(present.Contains))
        {
            settings.Add(new($"Node:Programme:LaneRecognition:{index++}", recognised));
        }

        return settings;
    }
}
