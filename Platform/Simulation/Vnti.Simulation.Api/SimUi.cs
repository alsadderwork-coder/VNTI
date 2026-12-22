using System.Collections.Concurrent;
using System.Net;

namespace Vnti.Simulation.Api;

/// <summary>
/// The look of the simulator's provider pages: a checkout, an identity check and two government consoles that a demo
/// audience can follow like the real thing. Every page carries the synthetic banner and a fictional provider name; none
/// uses a real provider's name, logo or layout.
/// </summary>
internal static class SimUi
{
    /// <summary>Country names for the demo members (ISO 3166-1 alpha-2), for display only.</summary>
    public static readonly IReadOnlyDictionary<string, string> CountryNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["JM"] = "Jamaica", ["TT"] = "Trinidad and Tobago", ["BB"] = "Barbados", ["GY"] = "Guyana", ["BS"] = "The Bahamas",
        ["HT"] = "Haiti", ["SR"] = "Suriname", ["BZ"] = "Belize", ["JO"] = "Jordan",
        ["KE"] = "Kenya", ["RW"] = "Rwanda", ["UG"] = "Uganda", ["GH"] = "Ghana", ["NG"] = "Nigeria", ["SN"] = "Senegal", ["CI"] = "Côte d'Ivoire", ["AO"] = "Angola", ["ZM"] = "Zambia", ["ZA"] = "South Africa",
    };

    /// <summary>A local time zone per demo member, so a console defaults to the checkpoint's own clock.</summary>
    public static readonly IReadOnlyDictionary<string, string> TimeZones = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["JM"] = "America/Jamaica", ["TT"] = "America/Port_of_Spain", ["BB"] = "America/Barbados", ["GY"] = "America/Guyana", ["BS"] = "America/Nassau",
        ["HT"] = "America/Port-au-Prince", ["SR"] = "America/Paramaribo", ["BZ"] = "America/Belize", ["JO"] = "Asia/Amman",
        ["KE"] = "Africa/Nairobi", ["RW"] = "Africa/Kigali", ["UG"] = "Africa/Kampala", ["GH"] = "Africa/Accra", ["NG"] = "Africa/Lagos", ["SN"] = "Africa/Dakar", ["CI"] = "Africa/Abidjan", ["AO"] = "Africa/Luanda", ["ZM"] = "Africa/Lusaka", ["ZA"] = "Africa/Johannesburg",
    };

    // ADR-073: the operator merchant collects for countries in operator mode.
    public static string CountryName(string code) => code == "operator" ? "VNTI operator (collects for member countries)" : CountryNames.TryGetValue(code, out var name) ? name : code.ToUpperInvariant();

    public static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    public static string Mask(string number) => number.Length <= 3 ? "***" : new string('•', number.Length - 3) + number[^3..];

    /// <summary>A full page in the provider look. <paramref name="brand"/> is the fictional provider shown in the top bar.</summary>
    public static string Page(string title, string brand, string accent, string body, string? nav = null) => $$"""
        <!doctype html>
        <html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
        <title>{{E(title)}} · {{E(brand)}}</title>
        <style>:root { --accent: {{accent}}; }</style>
        {{Css}}
        </head>
        <body>
          <div class="sim-banner" role="note">SIMULATOR · synthetic data only · not a real provider or government system</div>
          <header class="top"><div class="wrap top-in">
            <a class="brand" href="/"><span class="mark" aria-hidden="true"></span>{{E(brand)}}</a>
            <nav>{{nav ?? DefaultNav}}</nav>
          </div></header>
          <main class="wrap">{{body}}</main>
          <footer class="wrap foot">VNTI provider simulator. Fictional providers, synthetic records, signed callbacks to the local nodes.</footer>
        </body></html>
        """;

    private const string DefaultNav = """
        <a href="/">Simulators</a><a href="/national-console">National ETA</a><a href="/border-console">Border and airline</a><a href="/mailbox">Mailbox</a>
        """;

    public const string Css = """
        <style>
          *, *::before, *::after { box-sizing: border-box; }
          [hidden] { display: none !important; }
          :root { --ink: #0f172a; --muted: #64748b; --line: #e2e8f0; --bg: #f6f7fb; --card: #ffffff; --ok: #047857; --warn: #b45309; --bad: #b91c1c; --radius: 14px; }
          html { -webkit-text-size-adjust: 100%; }
          body { margin: 0; font: 15px/1.5 ui-sans-serif, system-ui, -apple-system, "Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif; color: var(--ink); background: var(--bg); }
          .wrap { max-width: 1120px; margin: 0 auto; padding: 0 20px; }
          .sim-banner { background: repeating-linear-gradient(-45deg, #fde68a 0 12px, #fcd34d 12px 24px); color: #422006; font-size: 12px; font-weight: 600; letter-spacing: .02em; text-align: center; padding: 6px 12px; }
          .top { background: #fff; border-bottom: 1px solid var(--line); position: sticky; top: 0; z-index: 5; }
          .top-in { display: flex; align-items: center; justify-content: space-between; height: 60px; gap: 16px; }
          .brand { display: flex; align-items: center; gap: 10px; font-weight: 700; font-size: 17px; color: var(--ink); text-decoration: none; letter-spacing: -.01em; }
          .mark { width: 26px; height: 26px; border-radius: 8px; background: conic-gradient(from 210deg, var(--accent), color-mix(in oklab, var(--accent) 45%, white), var(--accent)); box-shadow: inset 0 0 0 1px rgba(0,0,0,.08); }
          nav { display: flex; gap: 4px; flex-wrap: wrap; }
          nav a { color: var(--muted); text-decoration: none; font-size: 14px; padding: 6px 10px; border-radius: 8px; }
          nav a:hover { background: #f1f5f9; color: var(--ink); }
          main.wrap { padding-top: 28px; padding-bottom: 40px; }
          h1 { font-size: 26px; letter-spacing: -.02em; margin: 0 0 6px; }
          h2 { font-size: 18px; margin: 0 0 12px; letter-spacing: -.01em; }
          h3 { font-size: 15px; margin: 0 0 8px; }
          p { margin: 0 0 12px; }
          .lead { color: var(--muted); margin-bottom: 22px; }
          .muted { color: var(--muted); }
          .small { font-size: 13px; }
          .mono { font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace; font-size: 13px; }
          .card { background: var(--card); border: 1px solid var(--line); border-radius: var(--radius); padding: 22px; box-shadow: 0 1px 2px rgba(15,23,42,.04), 0 8px 24px -12px rgba(15,23,42,.10); }
          .grid { display: grid; gap: 18px; }
          .g2 { grid-template-columns: repeat(2, minmax(0, 1fr)); }
          .g3 { grid-template-columns: repeat(3, minmax(0, 1fr)); }
          @media (max-width: 860px) { .g2, .g3 { grid-template-columns: 1fr; } }
          label.f { display: block; font-size: 13px; font-weight: 600; color: #334155; margin-bottom: 12px; }
          label.f > span.hint { font-weight: 400; color: var(--muted); }
          .in, select.in { display: block; width: 100%; margin-top: 6px; padding: 10px 12px; font: inherit; color: var(--ink); background: #fff; border: 1px solid #cbd5e1; border-radius: 10px; outline: none; transition: border-color .15s, box-shadow .15s; }
          .in:focus { border-color: var(--accent); box-shadow: 0 0 0 4px color-mix(in oklab, var(--accent) 18%, transparent); }
          .in[aria-invalid="true"] { border-color: var(--bad); }
          .row { display: flex; gap: 12px; } .row > * { flex: 1; }
          .btn { display: inline-flex; align-items: center; justify-content: center; gap: 8px; padding: 11px 18px; font: inherit; font-weight: 600; border-radius: 10px; border: 1px solid transparent; background: var(--accent); color: #fff; cursor: pointer; text-decoration: none; transition: transform .06s, filter .15s, background .15s; }
          .btn:hover { filter: brightness(1.06); } .btn:active { transform: translateY(1px); }
          .btn[disabled] { opacity: .55; cursor: not-allowed; }
          .btn.ghost { background: #fff; color: var(--ink); border-color: #cbd5e1; }
          .btn.danger { background: var(--bad); }
          .btn.block { width: 100%; padding: 14px 18px; font-size: 16px; }
          .btn.sm { padding: 6px 10px; font-size: 13px; border-radius: 8px; }
          .pill { display: inline-flex; align-items: center; gap: 6px; padding: 2px 10px; font-size: 12px; font-weight: 600; border-radius: 999px; background: #f1f5f9; color: #334155; }
          .pill.ok { background: #ecfdf5; color: var(--ok); } .pill.warn { background: #fffbeb; color: var(--warn); } .pill.bad { background: #fef2f2; color: var(--bad); }
          .alert { border-radius: 12px; padding: 12px 14px; margin-bottom: 16px; font-size: 14px; border: 1px solid; }
          .alert.ok { background: #ecfdf5; border-color: #a7f3d0; color: #065f46; } .alert.bad { background: #fef2f2; border-color: #fecaca; color: #7f1d1d; } .alert.info { background: #eff6ff; border-color: #bfdbfe; color: #1e3a8a; }
          table.t { width: 100%; border-collapse: collapse; font-size: 14px; }
          table.t th { text-align: left; font-size: 12px; text-transform: uppercase; letter-spacing: .04em; color: var(--muted); font-weight: 600; padding: 10px 12px; border-bottom: 1px solid var(--line); background: #f8fafc; }
          table.t td { padding: 12px; border-bottom: 1px solid var(--line); vertical-align: middle; }
          table.t tr:last-child td { border-bottom: 0; }
          .tbl { overflow-x: auto; border: 1px solid var(--line); border-radius: 12px; background: #fff; }
          .tabs { display: flex; gap: 6px; flex-wrap: wrap; margin-bottom: 18px; }
          .tabs a { padding: 7px 14px; border-radius: 999px; border: 1px solid var(--line); background: #fff; color: var(--ink); text-decoration: none; font-size: 14px; }
          .tabs a.on { background: var(--ink); color: #fff; border-color: var(--ink); }
          .sim-ctl { border: 1.5px dashed #f59e0b; background: #fffbeb; border-radius: 12px; padding: 12px 14px; margin: 14px 0; font-size: 13px; color: #78350f; }
          .sim-ctl strong { display: block; margin-bottom: 6px; font-size: 12px; text-transform: uppercase; letter-spacing: .05em; }
          .foot { color: var(--muted); font-size: 12px; padding-bottom: 28px; }
          .empty { text-align: center; color: var(--muted); padding: 36px 12px; }
          .spin { width: 18px; height: 18px; border-radius: 50%; border: 2.5px solid rgba(255,255,255,.45); border-top-color: #fff; animation: spin .8s linear infinite; }
          @keyframes spin { to { transform: rotate(360deg); } }
          @keyframes rise { from { opacity: 0; transform: translateY(6px); } to { opacity: 1; transform: none; } }
          .rise { animation: rise .35s ease both; }
          dialog { border: 0; border-radius: 18px; padding: 0; width: min(420px, 92vw); box-shadow: 0 30px 80px -20px rgba(15,23,42,.45); }
          dialog::backdrop { background: rgba(15,23,42,.45); backdrop-filter: blur(2px); }
          @media (prefers-reduced-motion: reduce) { *, *::before, *::after { animation: none !important; transition: none !important; } }
        </style>
        """;
}

/// <summary>What the government consoles sent to the nodes, newest first, so the person driving the demo sees each answer.</summary>
internal static class ConsoleLog
{
    private static readonly ConcurrentQueue<ConsoleLogEntry> Entries = new();

    public static void Add(string console, string country, string summary, Delivery delivery)
    {
        Entries.Enqueue(new ConsoleLogEntry(DateTimeOffset.UtcNow, console, country.ToUpperInvariant(), summary, delivery.Status, delivery.Body.Length > 600 ? delivery.Body[..600] + "…" : delivery.Body));
        while (Entries.Count > 60 && Entries.TryDequeue(out _))
        {
        }
    }

    public static IEnumerable<ConsoleLogEntry> For(string console) => Entries.Where(e => e.Console == console).Reverse();
}

internal sealed record ConsoleLogEntry(DateTimeOffset At, string Console, string Country, string Summary, int Status, string Body);
