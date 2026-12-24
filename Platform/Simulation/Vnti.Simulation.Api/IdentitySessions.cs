using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Vnti.Simulation.Api;

/// <summary>What the node sends to open a destination identity session (ADR-034).</summary>
public sealed record IdentitySessionStart(string Reference, string DocumentType, string IssuingCountry, string DocumentNumber, string GivenNames, string Surname, DateOnly DateOfBirth, string Nationality, string? ResultUrl);

public sealed record IdentitySessionRecord(string SessionId, string Country, IdentitySessionStart Request, DateTimeOffset OpenedAt)
{
    public string Status { get; set; } = "open";
}

/// <summary>
/// A simulated destination identity provider (ADR-034): the traveller opens the session page, "reads the chip" and "takes
/// a selfie", and the provider posts the outcomes to the destination's node, signed. Synthetic only; no image is taken.
/// </summary>
public static class IdentitySessions
{
    public static readonly ConcurrentDictionary<string, IdentitySessionRecord> Sessions = new(StringComparer.Ordinal);

    public static IResult Start(string country, IdentitySessionStart request, SimulatorState state, SimulatorOptions settings)
    {
        if (state.IsDown("identity"))
        {
            return Results.StatusCode(503);
        }

        var id = "ids_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
        Sessions[id] = new IdentitySessionRecord(id, country.ToUpperInvariant(), request, DateTimeOffset.UtcNow);
        return Results.Ok(new { sessionId = id, sessionUrl = $"{settings.PublicBaseUrl.TrimEnd('/')}/identity/{id}" });
    }

    public const string Brand = "SimID Verify";
    private const string Accent = "#0f766e";

    public static IResult Page(string id, string? returnTo = null) => !Sessions.TryGetValue(id, out var session)
        ? Results.NotFound()
        : Results.Content(session.Status == "open" ? StepsPage(session, SafeReturn(returnTo)) : ResultPage(session, null, SafeReturn(returnTo)), "text/html");

    /// <summary>
    /// Ahmad 22 December 2026: a provider step looks like the real one, the portal sends the traveller here and the
    /// provider sends them back. Only an absolute http(s) address is followed; anything else is dropped.
    /// </summary>
    public static string? SafeReturn(string? returnTo) =>
        Uri.TryCreate(returnTo, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) ? uri.ToString() : null;

    /// <summary>The link back to the portal, and a script that follows it after a few seconds.</summary>
    public static string ReturnBlock(string? returnTo, string label) => returnTo is null
        ? "<p class=\"small muted\">You can close this page and return to your application.</p>"
        : $$"""
            <p style="margin-top:18px"><a class="btn" id="back" href="{{SimUi.E(returnTo)}}">{{SimUi.E(label)}}</a></p>
            <p class="small muted">Taking you back in <span id="secs">4</span> seconds.</p>
            <script>(() => { let n = 4; const s = document.getElementById("secs"); const t = setInterval(() => { n--; s.textContent = n; if (n <= 0) { clearInterval(t); location.href = document.getElementById("back").href; } }, 1000); })();</script>
            """;

    /// <summary>The page shown once the session is complete: what the destination received and what happens next.</summary>
    public static string ResultPage(IdentitySessionRecord session, int? callbackStatus, string? returnTo = null)
    {
        var (tone, icon, heading, text) = session.Status switch
        {
            "passed" => ("ok", "✓", "Identity confirmed", "Your passport chip and your selfie match. The destination has your result and will continue with your application."),
            "review" => ("warn", "…", "Sent for officer review", "The checks finished, but the face match was not conclusive. An officer of the destination will look at your application; you do not need to do anything now."),
            _ => ("bad", "!", "We could not confirm your identity", "The liveness check did not pass. The destination has been told and will contact you about your application."),
        };
        var delivered = callbackStatus is null ? string.Empty
            : $"<p class=\"small muted\">Result delivered to {SimUi.E(SimUi.CountryName(session.Country))}: HTTP {callbackStatus}.</p>";
        return SimUi.Page("Identity verification", Brand, Accent, $$"""
            <div class="card rise" style="max-width:560px;margin:0 auto;text-align:center">
              <div class="res {{tone}}">{{icon}}</div>
              <h1>{{heading}}</h1>
              <p class="lead">{{text}}</p>
              {{delivered}}
              {{ReturnBlock(returnTo, "Back to your application")}}
            </div>
            <style>.res { width: 72px; height: 72px; margin: 6px auto 16px; border-radius: 50%; display: grid; place-items: center; font-size: 32px; font-weight: 700; }
              .res.ok { background: #ecfdf5; color: var(--ok); } .res.warn { background: #fffbeb; color: var(--warn); } .res.bad { background: #fef2f2; color: var(--bad); }</style>
            """, nav: "<span class=\"small muted\">Identity check (simulated)</span>");
    }

    /// <summary>The provider's list of sessions, newest first, so the person driving a demo can reopen one.</summary>
    public static string List()
    {
        var rows = new StringBuilder();
        foreach (var s in Sessions.Values.OrderByDescending(s => s.OpenedAt).Take(100))
        {
            var tone = s.Status switch { "passed" => "ok", "review" => "warn", "failed" => "bad", _ => string.Empty };
            rows.Append(CultureInfo.InvariantCulture, $"""
                <tr><td class="mono"><a href="/identity/{SimUi.E(s.SessionId)}">{SimUi.E(s.SessionId)}</a></td><td>{SimUi.E(SimUi.CountryName(s.Country))}</td>
                <td>{SimUi.E(s.Request.Surname)} · {SimUi.E(s.Request.IssuingCountry)} {SimUi.E(SimUi.Mask(s.Request.DocumentNumber))}</td>
                <td><span class="pill {tone}">{SimUi.E(s.Status)}</span></td><td class="mono small">{s.OpenedAt:yyyy-MM-dd HH:mm}</td></tr>
                """);
        }

        var table = rows.Length == 0
            ? "<div class=\"empty\">No sessions yet. A destination opens one when a first-time visitor's application reaches its identity step.</div>"
            : $"<div class=\"tbl\"><table class=\"t\"><tr><th>Session</th><th>Destination</th><th>Traveller</th><th>Status</th><th>Opened (UTC)</th></tr>{rows}</table></div>";
        return SimUi.Page("Identity sessions", Brand + " dashboard", Accent, $"""
            <h1>Identity sessions</h1>
            <p class="lead">Sessions the destinations opened with {Brand}. The traveller opens theirs from the application; you can also open one here.</p>
            {table}
            """);
    }

    private static string StepsPage(IdentitySessionRecord session, string? returnTo)
    {
        var r = session.Request;
        var destination = SimUi.CountryName(session.Country);
        var lead = $"{SimUi.E(destination)} asks {Brand} to confirm that you hold passport {SimUi.E(r.IssuingCountry)} {SimUi.E(SimUi.Mask(r.DocumentNumber))}. It takes about a minute.";
        var data = $"""
            <dt>Name</dt><dd>{SimUi.E(r.GivenNames)} {SimUi.E(r.Surname)}</dd>
            <dt>Date of birth</dt><dd>{r.DateOfBirth:dd MMM yyyy}</dd>
            <dt>Nationality</dt><dd>{SimUi.E(r.Nationality)}</dd>
            <dt>Passport</dt><dd class="mono">{SimUi.E(r.IssuingCountry)} {SimUi.E(SimUi.Mask(r.DocumentNumber))}</dd>
            """;
        const string outcomes = """
            <label class="opt"><input type="radio" name="outcome" value="passed" checked> All checks pass</label>
            <label class="opt"><input type="radio" name="outcome" value="review"> Low face match (officer review)</label>
            <label class="opt"><input type="radio" name="outcome" value="failed"> Liveness fails</label>
            """;
        var hidden = returnTo is null ? string.Empty : $"<input type=\"hidden\" name=\"return\" value=\"{SimUi.E(returnTo)}\">";
        return Wizard($"/identity/{SimUi.E(session.SessionId)}", lead, SimUi.E(destination), data, outcomes, hidden);
    }

    /// <summary>
    /// The provider's capture steps (consent, passport chip, selfie, send), shared by the destination session and the
    /// hosted capture a home portal sends its traveller to. <paramref name="recipient"/> and the other parts are HTML.
    /// </summary>
    public static string Wizard(string action, string lead, string recipient, string chipData, string outcomes, string hidden, bool sendsPhotos = false)
    {
        var photosText = sendsPhotos ? ", your passport photo and your selfie" : string.Empty;
        var body = $$"""
            <style>
              .idv { max-width: 640px; margin: 0 auto; }
              .steps { display: flex; gap: 8px; margin: 0 0 22px; padding: 0; list-style: none; counter-reset: s; }
              .steps li { flex: 1; font-size: 12px; color: var(--muted); counter-increment: s; }
              .steps li::before { content: counter(s); display: grid; place-items: center; width: 26px; height: 26px; border-radius: 50%; background: #e2e8f0; color: #475569; font-weight: 700; margin-bottom: 6px; transition: background .2s; }
              .steps li.on { color: var(--ink); font-weight: 600; } .steps li.on::before { background: var(--accent); color: #fff; }
              .steps li.done::before { content: "✓"; background: #ccfbf1; color: var(--accent); }
              .pane[hidden] { display: none; }
              .chk { display: flex; gap: 10px; align-items: flex-start; font-size: 14px; margin: 14px 0; } .chk input { margin-top: 4px; width: 18px; height: 18px; accent-color: var(--accent); }
              .nfc { position: relative; height: 190px; border-radius: 16px; background: linear-gradient(160deg, #f0fdfa, #e2e8f0); display: grid; place-items: center; overflow: hidden; margin-bottom: 16px; }
              .passport { width: 120px; height: 160px; border-radius: 10px; background: linear-gradient(160deg, #134e4a, #0f766e); box-shadow: 0 12px 30px -10px rgba(15,118,110,.6); display: grid; place-items: center; color: #ccfbf1; font-size: 11px; letter-spacing: .1em; transition: transform .6s cubic-bezier(.2,.8,.2,1); }
              .phone { position: absolute; width: 92px; height: 170px; border-radius: 18px; border: 4px solid #0f172a; background: #fff; right: 22%; top: 12px; transform: translateX(120px); transition: transform .7s cubic-bezier(.2,.8,.2,1); }
              .reading .phone { transform: translateX(0); } .reading .passport { transform: translateX(-40px); }
              .wave { position: absolute; left: calc(50% - 60px); top: 50%; width: 30px; height: 30px; border-radius: 50%; border: 2px solid var(--accent); opacity: 0; }
              .reading .wave { animation: wave 1.4s ease-out infinite; } .reading .wave:nth-child(2) { animation-delay: .45s; } .reading .wave:nth-child(3) { animation-delay: .9s; }
              @keyframes wave { from { transform: scale(.4); opacity: .8; } to { transform: scale(3); opacity: 0; } }
              .log { list-style: none; padding: 0; margin: 0 0 14px; font-size: 14px; } .log li { padding: 6px 0; display: flex; gap: 10px; align-items: center; color: var(--muted); } .log li.ok { color: var(--ink); } .log li.ok::before { content: "✓"; color: var(--ok); font-weight: 700; } .log li:not(.ok)::before { content: "○"; }
              .dg { display: grid; grid-template-columns: auto 1fr; gap: 6px 16px; font-size: 14px; background: #f8fafc; border: 1px solid var(--line); border-radius: 12px; padding: 14px; margin-bottom: 14px; } .dg dt { color: var(--muted); } .dg dd { margin: 0; font-weight: 600; }
              .cam { position: relative; height: 260px; border-radius: 16px; background: radial-gradient(circle at 50% 40%, #334155, #0f172a); display: grid; place-items: center; overflow: hidden; margin-bottom: 14px; }
              .oval { width: 150px; height: 200px; border-radius: 50%; border: 3px dashed rgba(255,255,255,.55); position: relative; }
              .live .oval { border-style: solid; border-color: #5eead4; animation: pulse 1.2s ease-in-out infinite; }
              @keyframes pulse { 50% { box-shadow: 0 0 0 10px rgba(94,234,212,.18); } }
              .face { position: absolute; inset: 26% 24% 20%; border-radius: 50% 50% 46% 46%; background: linear-gradient(#64748b, #475569); opacity: .55; }
              .prompt { position: absolute; bottom: 14px; left: 0; right: 0; text-align: center; color: #fff; font-weight: 600; text-shadow: 0 1px 2px rgba(0,0,0,.5); }
              .opt { display: flex; gap: 10px; align-items: center; padding: 8px 10px; border: 1px solid #fcd34d; background: #fff; border-radius: 8px; margin-top: 6px; cursor: pointer; } .opt input { accent-color: #b45309; }
              .actions { display: flex; justify-content: space-between; gap: 10px; margin-top: 8px; }
            </style>
            <div class="idv">
              <h1>Verify your identity</h1>
              <p class="lead">{{lead}}</p>
              <ol class="steps"><li class="on">Consent</li><li>Passport chip</li><li>Selfie</li><li>Send</li></ol>
              <form method="post" action="{{action}}" id="f" class="card rise">{{hidden}}
                <section class="pane" data-step="0">
                  <h2>Before you start</h2>
                  <p class="muted">We will read the chip in your passport and take a short selfie video to check that you are a live person and the same person as the chip photo. {{Brand}} sends the result of each check{{photosText}} to {{recipient}}.</p>
                  <label class="chk"><input type="checkbox" id="consent"> <span>I agree that {{Brand}} checks my passport chip and selfie for {{recipient}}'s decision on my application.</span></label>
                  <div class="actions"><span></span><button class="btn" type="button" data-next disabled id="c0">Start</button></div>
                </section>
                <section class="pane" data-step="1" hidden>
                  <h2>Read your passport chip</h2>
                  <p class="muted">Hold the top of your phone against the back cover of your passport and keep still.</p>
                  <div class="nfc" id="nfc"><span class="wave"></span><span class="wave"></span><span class="wave"></span><div class="passport">PASSPORT</div><div class="phone"></div></div>
                  <ul class="log" id="chiplog"><li>Open a secure channel (PACE)</li><li>Read personal data (DG1)</li><li>Read the chip photo (DG2)</li><li>Check the issuer's signature (Passive Authentication)</li></ul>
                  <dl class="dg" id="dg" hidden>{{chipData}}</dl>
                  <div class="actions"><button class="btn ghost" type="button" data-back>Back</button><button class="btn" type="button" id="scan">Scan chip</button><button class="btn" type="button" data-next hidden id="c1">Continue</button></div>
                </section>
                <section class="pane" data-step="2" hidden>
                  <h2>Take a selfie</h2>
                  <p class="muted">Put your face in the oval and follow the prompts. Good light, no glasses or hat.</p>
                  <div class="cam" id="cam"><div class="oval"><div class="face"></div></div><div class="prompt" id="prompt">Ready when you are</div></div>
                  <div class="sim-ctl"><strong>Simulator: choose the result</strong>No camera is used; the pictures are drawn.
                    {{outcomes}}
                  </div>
                  <div class="actions"><button class="btn ghost" type="button" data-back>Back</button><button class="btn" type="button" id="live">Start liveness check</button><button class="btn" type="button" data-next hidden id="c2">Continue</button></div>
                </section>
                <section class="pane" data-step="3" hidden>
                  <h2>Send to {{recipient}}</h2>
                  <p class="muted">{{Brand}} will send the outcome of the chip check, the liveness check and the face match, each with its confidence. {{recipient}} decides what they mean for your application.</p>
                  <div class="actions"><button class="btn ghost" type="button" data-back>Back</button><button class="btn" type="submit" id="send">Send result</button></div>
                </section>
              </form>
            </div>
            <script>
            (() => {
              const panes = [...document.querySelectorAll(".pane")], dots = [...document.querySelectorAll(".steps li")];
              let at = 0;
              const show = i => { at = i; panes.forEach((p, n) => p.hidden = n !== i); dots.forEach((d, n) => { d.className = n < i ? "done" : n === i ? "on" : ""; }); };
              document.querySelectorAll("[data-next]").forEach(b => b.addEventListener("click", () => show(at + 1)));
              document.querySelectorAll("[data-back]").forEach(b => b.addEventListener("click", () => show(at - 1)));
              const consent = document.getElementById("consent"); consent.addEventListener("change", () => document.getElementById("c0").disabled = !consent.checked);
              const wait = ms => new Promise(r => setTimeout(r, ms));
              document.getElementById("scan").addEventListener("click", async e => {
                e.target.disabled = true; e.target.textContent = "Reading…"; document.getElementById("nfc").classList.add("reading");
                for (const li of document.querySelectorAll("#chiplog li")) { await wait(650); li.classList.add("ok"); }
                document.getElementById("nfc").classList.remove("reading"); document.getElementById("dg").hidden = false;
                e.target.hidden = true; document.getElementById("c1").hidden = false;
              });
              document.getElementById("live").addEventListener("click", async e => {
                e.target.disabled = true; const cam = document.getElementById("cam"), p = document.getElementById("prompt"); cam.classList.add("live");
                for (const t of ["Look straight at the camera", "Turn your head slightly left", "Now slightly right", "Blink", "Hold still"]) { p.textContent = t; await wait(800); }
                cam.classList.remove("live"); p.textContent = "Captured (simulated)"; e.target.hidden = true; document.getElementById("c2").hidden = false;
              });
              document.getElementById("f").addEventListener("submit", () => { const s = document.getElementById("send"); s.disabled = true; s.innerHTML = '<span class="spin"></span> Sending…'; });
            })();
            </script>
            """;
        return SimUi.Page("Identity verification", Brand, Accent, body, nav: "<span class=\"small muted\">Identity check (simulated)</span>");
    }

    public static async Task<(IdentitySessionRecord? Session, int CallbackStatus)> CompleteAsync(string id, string outcome, SimulatorOptions settings, IHttpClientFactory clients, JsonSerializerOptions json)
    {
        if (!Sessions.TryGetValue(id, out var session) || session.Status != "open")
        {
            return (null, 0);
        }

        if (!settings.TryGetIntegration(session.Country, out var baseUrl) || !settings.WebhookSecrets.TryGetValue(session.Country, out var secret))
        {
            return (session, 0);
        }

        session.Status = outcome;
        object[] checks = outcome switch
        {
            "failed" => [Check("ChipPassiveAuthentication", "passed", 1m), Check("Liveness", "failed", 0.12m), Check("FaceMatch", "notchecked", null)],
            "review" => [Check("ChipPassiveAuthentication", "passed", 1m), Check("Liveness", "passed", 0.97m), Check("FaceMatch", "inconclusive", 0.82m)],
            _ => [Check("ChipPassiveAuthentication", "passed", 1m), Check("Liveness", "passed", 0.98m), Check("FaceMatch", "passed", 0.97m)],
        };
        var body = JsonSerializer.Serialize(new { reference = session.Request.Reference, sessionId = id, checks }, json);
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var signature = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"identity.{timestamp}.{body}")));
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(baseUrl), "identity/v1/sessions/result")) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        message.Headers.Add("X-Vnti-Signature", $"t={timestamp},v1={signature}");
        using var response = await clients.CreateClient("nodes").SendAsync(message);
        return (session, (int)response.StatusCode);
    }

    private static object Check(string kind, string outcome, decimal? confidence) => new { kind, outcome, confidence };

    private static string Mask(string number) => number.Length <= 3 ? "***" : new string('*', number.Length - 3) + number[^3..];
}
