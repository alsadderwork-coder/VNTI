using System.Globalization;

namespace Vnti.Simulation.Api;

/// <summary>
/// The hosted checkout of the fictional provider "SimPay": order summary, card form, test cards and a simulated 3-D Secure
/// step, so a demo looks like a real payment. The card fields have no name and are never submitted: only the outcome the
/// test card stands for is posted back, and the existing completion sends the signed webhook to the merchant node.
/// </summary>
internal static class CheckoutPage
{
    public const string Brand = "SimPay";
    private const string Accent = "#4f46e5";

    /// <summary>The only numbers the page accepts. They start with 9 (ISO/IEC 7812 national assignment), so no card network issues them.</summary>
    public static readonly IReadOnlyList<(string Number, string Outcome, string Label)> TestCards =
    [
        ("9000 0000 0000 0001", "paid", "Approved"),
        ("9000 0000 0000 0002", "declined", "Declined by the issuer"),
        ("9000 0000 0000 0003", "3ds", "Asks for a 3-D Secure code (123456)"),
    ];

    public static string Render(CheckoutRecord checkout)
    {
        var amount = $"{SimUi.E(checkout.Currency)} {checkout.Amount.ToString("N2", CultureInfo.InvariantCulture)}";
        var merchant = $"{SimUi.CountryName(checkout.Merchant)}";
        var cards = string.Concat(TestCards.Select(c => $"""
            <button type="button" class="tc" data-number="{c.Number}"><span class="mono">{c.Number}</span><span class="muted small">{SimUi.E(c.Label)}</span></button>
            """));

        var pay = checkout.Status == "open"
            ? $$"""
                <form id="card" class="card rise" novalidate autocomplete="off">
                  <h2>Pay with card</h2>
                  <div id="err" class="alert bad" hidden></div>
                  <label class="f">Name on card<input class="in" id="holder" autocomplete="off" spellcheck="false" placeholder="As shown on the test card"></label>
                  <label class="f">Card number
                    <div class="cardno"><input class="in mono" id="number" inputmode="numeric" autocomplete="off" maxlength="23" placeholder="9000 0000 0000 0001"><span class="net" id="net" aria-hidden="true">SIM</span></div>
                  </label>
                  <div class="row">
                    <label class="f">Expiry<input class="in mono" id="expiry" inputmode="numeric" autocomplete="off" maxlength="5" placeholder="MM/YY"></label>
                    <label class="f">Security code<input class="in mono" id="cvc" inputmode="numeric" autocomplete="off" maxlength="3" placeholder="123"></label>
                  </div>
                  <button class="btn block" id="pay" type="submit"><span id="paytext">Pay {{amount}}</span></button>
                  <p class="small muted center">Card details stay in this page. {{Brand}} posts only the result to the merchant.</p>
                  <div class="sim-ctl"><strong>Simulator test cards</strong>Only these numbers are accepted; any expiry in the future, any 3-digit code.
                    <div class="tcs">{{cards}}</div>
                  </div>
                </form>
                <p class="center small"><a href="{{SimUi.E(checkout.ReturnUrl)}}" class="muted">Cancel and return to the merchant</a></p>
                """
            : $"""
                <div class="card rise center">
                  <div class="state {(checkout.Status == "paid" ? "ok" : "bad")}">{(checkout.Status == "paid" ? "✓" : "!")}</div>
                  <h2>{(checkout.Status == "paid" ? "This order is paid" : "This payment did not go through")}</h2>
                  <p class="muted">Status: {SimUi.E(checkout.Status)}</p>
                  <a class="btn" href="{SimUi.E(Payments.ReturnAddress(checkout))}">Return to the merchant</a>
                </div>
                """;

        var body = $$"""
            <style>
              .co { display: grid; grid-template-columns: 1fr 1.1fr; gap: 28px; align-items: start; max-width: 940px; margin: 0 auto; }
              @media (max-width: 860px) { .co { grid-template-columns: 1fr; } }
              .sum { background: linear-gradient(155deg, #1e1b4b, #312e81 55%, #4338ca); color: #e0e7ff; border-radius: 18px; padding: 26px; position: relative; overflow: hidden; }
              .sum::after { content: ""; position: absolute; inset: auto -60px -80px auto; width: 220px; height: 220px; border-radius: 50%; background: radial-gradient(circle, rgba(165,180,252,.35), transparent 70%); }
              .sum .mer { display: flex; align-items: center; gap: 12px; margin-bottom: 26px; }
              .sum .flag { width: 40px; height: 40px; border-radius: 12px; background: rgba(255,255,255,.12); display: grid; place-items: center; font-weight: 700; color: #fff; letter-spacing: .04em; }
              .sum .total { font-size: 40px; font-weight: 700; color: #fff; letter-spacing: -.02em; margin: 4px 0 18px; }
              .sum dl { display: grid; grid-template-columns: auto 1fr; gap: 6px 16px; font-size: 13px; margin: 0; }
              .sum dt { color: #a5b4fc; } .sum dd { margin: 0; color: #fff; word-break: break-all; }
              .sum .lock { margin-top: 22px; font-size: 12px; color: #c7d2fe; display: flex; gap: 8px; align-items: center; }
              .cardno { position: relative; } .cardno .net { position: absolute; right: 10px; top: 50%; transform: translateY(-30%); font-size: 11px; font-weight: 800; letter-spacing: .08em; color: var(--accent); background: #eef2ff; padding: 3px 7px; border-radius: 6px; }
              .tcs { display: grid; gap: 6px; margin-top: 10px; }
              .tc { display: flex; justify-content: space-between; gap: 10px; align-items: center; padding: 8px 10px; border: 1px solid #fcd34d; background: #fff; border-radius: 8px; cursor: pointer; font: inherit; text-align: left; }
              .tc:hover { border-color: #f59e0b; } .tc .mono { white-space: nowrap; } .tc .muted { text-align: right; }
              .center { text-align: center; }
              .state { width: 64px; height: 64px; margin: 4px auto 14px; border-radius: 50%; display: grid; place-items: center; font-size: 30px; font-weight: 700; }
              .state.ok { background: #ecfdf5; color: var(--ok); } .state.bad { background: #fef2f2; color: var(--bad); }
              .otp { letter-spacing: .5em; text-align: center; font-size: 22px; }
              .bank { padding: 22px; } .bank .bh { display: flex; justify-content: space-between; align-items: center; margin-bottom: 14px; }
              .over { position: fixed; inset: 0; background: rgba(248,250,252,.86); backdrop-filter: blur(3px); display: grid; place-items: center; z-index: 20; }
              .over .spin { width: 42px; height: 42px; border-color: #c7d2fe; border-top-color: var(--accent); margin: 0 auto 14px; }
            </style>
            <div class="co">
              <section class="sum rise">
                <div class="mer"><div class="flag">{{SimUi.E(checkout.Merchant)}}</div><div><div style="color:#fff;font-weight:600">{{SimUi.E(merchant)}}</div><div class="small">Demo merchant · VNTI fees</div></div></div>
                <div class="small">Amount due</div>
                <div class="total">{{amount}}</div>
                <dl>
                  <dt>Item</dt><dd>{{SimUi.E(checkout.Description)}}</dd>
                  <dt>Order</dt><dd class="mono">{{checkout.OrderId}}</dd>
                  <dt>Checkout</dt><dd class="mono">{{SimUi.E(checkout.CheckoutId)}}</dd>
                </dl>
                <div class="lock">🔒 Hosted by {{Brand}} (fictional provider). The merchant never sees card details.</div>
              </section>
              <section>{{pay}}</section>
            </div>
            <form id="done" method="post" action="/pay/{{SimUi.E(checkout.CheckoutId)}}" hidden><input type="hidden" name="outcome" id="outcome"></form>
            <dialog id="tds">
              <div class="bank">
                <div class="bh"><strong>SimBank secure check</strong><span class="pill">3-D Secure (simulated)</span></div>
                <p class="small muted">Approve a payment of <strong>{{amount}}</strong> to {{SimUi.E(merchant)}}. We sent a one-time code to your phone ending ••12.</p>
                <div id="tdserr" class="alert bad" hidden></div>
                <label class="f">One-time code<input class="in mono otp" id="otp" inputmode="numeric" maxlength="6" autocomplete="one-time-code"></label>
                <div class="sim-ctl"><strong>Simulator</strong>The code is 123456. Three wrong codes decline the payment.</div>
                <div class="row"><button class="btn ghost" type="button" id="tdscancel">Cancel</button><button class="btn" type="button" id="tdsok">Confirm</button></div>
              </div>
            </dialog>
            <div class="over" id="over" hidden><div class="center"><div class="spin"></div><strong id="overtext">Completing payment…</strong><p class="small muted">Do not close this page.</p></div></div>
            <script>
            (() => {
              const cards = { "9000000000000001": "paid", "9000000000000002": "declined", "9000000000000003": "3ds" };
              const $ = id => document.getElementById(id);
              const form = $("card"); if (!form) return;
              const err = $("err"), pay = $("pay"), payText = $("paytext").textContent;
              let tries = 0;
              const digits = v => v.replace(/\D/g, "");
              $("number").addEventListener("input", e => { const d = digits(e.target.value).slice(0, 19); e.target.value = d.replace(/(.{4})/g, "$1 ").trim(); });
              $("expiry").addEventListener("input", e => { const d = digits(e.target.value).slice(0, 4); e.target.value = d.length > 2 ? d.slice(0, 2) + "/" + d.slice(2) : d; });
              $("cvc").addEventListener("input", e => { e.target.value = digits(e.target.value).slice(0, 3); });
              document.querySelectorAll(".tc").forEach(b => b.addEventListener("click", () => {
                $("number").value = b.dataset.number; $("holder").value ||= "TEST HOLDER";
                const d = new Date(); $("expiry").value = String(d.getMonth() + 1).padStart(2, "0") + "/" + String((d.getFullYear() + 3) % 100).padStart(2, "0");
                $("cvc").value = "123"; err.hidden = true;
              }));
              const fail = (msg, fields) => { err.innerHTML = msg; err.hidden = false; form.querySelectorAll(".in").forEach(i => i.removeAttribute("aria-invalid")); (fields || []).forEach(f => $(f).setAttribute("aria-invalid", "true")); };
              const busy = on => { pay.disabled = on; pay.innerHTML = on ? '<span class="spin"></span> Processing…' : "<span>" + payText + "</span>"; };
              const finish = (outcome, text) => { $("outcome").value = outcome; $("overtext").textContent = text; $("over").hidden = false; setTimeout(() => $("done").submit(), 700); };
              window.simGiveUp = () => finish("declined", "Returning to the merchant…");
              form.addEventListener("submit", e => {
                e.preventDefault();
                const number = digits($("number").value), exp = $("expiry").value.split("/"), cvc = $("cvc").value;
                if (!$("holder").value.trim()) return fail("Enter the name on the card.", ["holder"]);
                const outcome = cards[number];
                if (!outcome) return fail("This simulator accepts only the test cards listed below. Other numbers are refused and never leave this page.", ["number"]);
                const month = parseInt(exp[0], 10), year = 2000 + parseInt(exp[1], 10), now = new Date();
                if (!(month >= 1 && month <= 12) || isNaN(year) || new Date(year, month, 1) <= now) return fail("Enter an expiry date in the future (MM/YY).", ["expiry"]);
                if (cvc.length !== 3) return fail("Enter the 3-digit security code.", ["cvc"]);
                err.hidden = true; busy(true);
                setTimeout(() => {
                  busy(false);
                  if (outcome === "paid") return finish("paid", "Payment approved. Returning to the merchant…");
                  if (outcome === "declined") return fail('Your card was declined by the issuer (simulated). Try another test card, or <a href="#" onclick="simGiveUp();return false">return to the merchant without paying</a>.', ["number"]);
                  $("otp").value = ""; $("tdserr").hidden = true; $("tds").showModal(); $("otp").focus();
                }, 1100);
              });
              $("tdsok").addEventListener("click", () => {
                if ($("otp").value === "123456") { $("tds").close(); return finish("paid", "Payment approved. Returning to the merchant…"); }
                tries++;
                if (tries >= 3) { $("tds").close(); return finish("declined", "Authentication failed. Returning to the merchant…"); }
                $("tdserr").textContent = "That code is not right. " + (3 - tries) + " attempt(s) left."; $("tdserr").hidden = false;
              });
              $("tdscancel").addEventListener("click", () => { $("tds").close(); fail("You cancelled the bank check. Try again or use another test card."); });
            })();
            </script>
            """;
        return SimUi.Page("Checkout", Brand, Accent, body, nav: "<span class=\"small muted\">Secure checkout (simulated)</span>");
    }

    /// <summary>The provider's own list of checkouts, newest first, so the person driving a demo can reopen one.</summary>
    public static string List(SimulatorState state)
    {
        var rows = new System.Text.StringBuilder();
        foreach (var c in state.Checkouts.Values.OrderByDescending(c => c.CreatedAt).Take(100))
        {
            var tone = c.Status switch { "paid" => "ok", "open" => string.Empty, _ => "bad" };
            var extra = (c.Refunded > 0 ? $" · refunded {c.Refunded.ToString("N2", CultureInfo.InvariantCulture)}" : string.Empty) + (c.ChargedBack ? " · charged back" : string.Empty);
            rows.Append(CultureInfo.InvariantCulture, $"""
                <tr><td class="mono"><a href="/pay/{SimUi.E(c.CheckoutId)}">{SimUi.E(c.CheckoutId[..Math.Min(16, c.CheckoutId.Length)])}…</a></td><td>{SimUi.E(SimUi.CountryName(c.Merchant))}</td>
                <td>{SimUi.E(c.Description)}</td><td class="mono">{SimUi.E(c.Currency)} {c.Amount.ToString("N2", CultureInfo.InvariantCulture)}</td>
                <td><span class="pill {tone}">{SimUi.E(c.Status)}</span><span class="small muted">{SimUi.E(extra)}</span></td><td class="mono small">{c.CreatedAt:yyyy-MM-dd HH:mm}</td></tr>
                """);
        }

        var table = rows.Length == 0
            ? "<div class=\"empty\">No checkouts yet. One opens when a traveller presses Pay in the traveller portal.</div>"
            : $"<div class=\"tbl\"><table class=\"t\"><tr><th>Checkout</th><th>Merchant</th><th>Item</th><th>Amount</th><th>Status</th><th>Created (UTC)</th></tr>{rows}</table></div>";
        return SimUi.Page("Checkouts", Brand + " dashboard", Accent, $"""
            <h1>Checkouts</h1>
            <p class="lead">Every checkout the merchants (one per member country) opened with {Brand}. Open one to pay it with a test card.</p>
            {table}
            """);
    }
}
