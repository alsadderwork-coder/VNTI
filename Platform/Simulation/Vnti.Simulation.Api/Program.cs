using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using Vnti.Simulation.Api;

// VNTI provider simulators (synthetic data only). Deterministic triggers are documented in
// docs/development/simulators.md; nothing here models a real provider's behaviour or data.
var builder = WebApplication.CreateBuilder(args);
var options = builder.Configuration.GetSection("Simulator").Get<SimulatorOptions>() ?? new SimulatorOptions();
builder.Services.AddSingleton(options);
builder.Services.AddSingleton<SimulatorState>();
builder.Services.AddSingleton<SyntheticChipIssuer>();
builder.Services.TryAddSingleton(TimeProvider.System);

// ADR-050: the simulated civil register and PKD of one member country (Jordan), like AMAN's simulation person profiles.
var register = builder.Configuration.GetSection("Simulator:CivilRegister").Get<CivilRegisterOptions>() ?? new CivilRegisterOptions();
builder.Services.AddSingleton<CivilRegisterLog>();
builder.Services.AddSingleton<CivilRegisterSeed>();
builder.Services.AddSingleton(register);
builder.Services.AddSingleton<ICivilRegisterStore>(string.IsNullOrWhiteSpace(register.ConnectionString)
    ? new InMemoryCivilRegisterStore()
    : new PostgresCivilRegisterStore(register.ConnectionString));
// The Checks page: watchlists and stolen documents (synthetic), in the simulators' database when one is configured.
var checksConnection = builder.Configuration["Simulator:Checks:ConnectionString"] is { Length: > 0 } checksDb ? checksDb : register.ConnectionString;
builder.Services.AddSingleton<IChecksStore>(string.IsNullOrWhiteSpace(checksConnection) ? new InMemoryChecksStore() : new PostgresChecksStore(checksConnection));
builder.Services.AddSingleton<ChecksState>();
builder.Services.AddHttpClient("webhooks", c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHttpClient("nodes", c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.ConfigureHttpJsonOptions(json => json.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);

// Demo data (local stack only): off unless the dev secrets tool turns it on.
builder.Services.AddSingleton(builder.Configuration.GetSection("Simulator:Seed").Get<DemoSeedOptions>() ?? new DemoSeedOptions());
builder.Services.AddSingleton<DemoSeeder>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<DemoSeeder>());

builder.AddTestData();

var app = builder.Build();
if (register.Enabled || !string.IsNullOrWhiteSpace(checksConnection))
{
    // Bounded retries: the database may still be starting with the stack.
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            if (register.Enabled)
            {
                await app.Services.GetRequiredService<ICivilRegisterStore>().InitialiseAsync(CancellationToken.None);
            }

            await app.Services.GetRequiredService<IChecksStore>().InitialiseAsync(CancellationToken.None);
            break;
        }
        catch (Exception e) when (attempt < 30 && e is Npgsql.NpgsqlException or System.Net.Sockets.SocketException)
        {
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }
}

if (register.Enabled)
{
    await app.Services.GetRequiredService<CivilRegisterSeed>().RunAsync(CancellationToken.None);
}

app.MapCivilRegister();
app.MapJordanWatchlist();
app.MapNationalWatchlists();
app.MapChecks();
app.MapTestData();
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

app.MapProviderConsoles(json);

app.MapGet("/", () => Results.Content(SimUi.Page("VNTI simulators", "VNTI simulators", "#0f172a", $$"""
    <style>.tiles { display: grid; grid-template-columns: repeat(auto-fill, minmax(250px, 1fr)); gap: 16px; margin-bottom: 26px; }
      .tile { display: block; text-decoration: none; color: inherit; transition: transform .15s, box-shadow .15s; } .tile:hover { transform: translateY(-2px); box-shadow: 0 14px 30px -14px rgba(15,23,42,.3); }
      .tile .k { font-size: 12px; text-transform: uppercase; letter-spacing: .06em; color: var(--muted); margin-bottom: 6px; } .tile h3 { font-size: 17px; } .tile p { color: var(--muted); font-size: 14px; margin: 0; }
      details.trg li { margin-bottom: 8px; font-size: 14px; }</style>
    <h1>Provider simulators</h1>
    <p class="lead">Fictional providers and government systems for the local and demo stacks. Every page uses synthetic data; each result reaches the nodes through the same signed callback a real provider would send.</p>
    <div class="tiles">
      <a class="card tile" href="/payments"><div class="k">Payment provider</div><h3>SimPay checkouts</h3><p>Hosted checkout with test cards and a 3-D Secure step. Opens from "Pay" in the traveller portal.</p></a>
      <a class="card tile" href="/identity"><div class="k">Identity provider</div><h3>SimID Verify sessions</h3><p>Consent, passport chip read and selfie liveness for first-time visitors.</p></a>
      <a class="card tile" href="/national-console"><div class="k">Government system</div><h3>National ETA console</h3><p>Linked ETA and eVisa records; revoke or suspend one and see the node's answer.</p></a>
      <a class="card tile" href="/border-console"><div class="k">Government system</div><h3>Border and airline feeds</h3><p>Record a crossing, an airline event or a booking for a granted traveller.</p></a>
      <a class="card tile" href="/print"><div class="k">Card bureau</div><h3>Card orders</h3><p>Physical pre-clearance cards ordered by the home services.</p></a>
      <a class="card tile" href="/residence/jo"><div class="k">Immigration records</div><h3>Residence permits</h3><p>Synthetic permits per member country (change jo in the address), checked when a resident signs up.</p></a>
      <a class="card tile" href="/verifier"><div class="k">Verifier</div><h3>Carrier and border check</h3><p>Ask a node whether a passport holds a valid authorisation.</p></a>
      <a class="card tile" href="/mailbox"><div class="k">Notifications</div><h3>Mailbox</h3><p>Every email and SMS the platform sent.</p></a>
      <a class="card tile" href="/checks"><div class="k">Government system</div><h3>Watchlists and stolen documents</h3><p>National watchlists per country, the shared UN list and SLTD, service switches and the queries each country made.</p></a>
      <a class="card tile" href="/outages"><div class="k">Resilience</div><h3>Provider outages</h3><p>Switch a provider off to show degraded operation.</p></a>
      <a class="card tile" href="/seed"><div class="k">Demo data</div><h3>Seed travellers</h3><p>Create the synthetic demo travellers and applications.</p></a>
      {{(register.Enabled ? $"<a class=\"card tile\" href=\"/registry/{register.Country.ToLowerInvariant()}\"><div class=\"k\">Civil register</div><h3>{register.Country} register and PKD</h3><p>Synthetic citizens and the CSCA material for chip checks.</p></a>" : string.Empty)}}
      {{(app.Services.GetRequiredService<TestDataOptions>().Enabled ? "<a class=\"card tile\" href=\"/test-data\"><div class=\"k\">Local tests only</div><h3>Delete a traveller</h3><p>Remove a traveller with everything, to register the same person again.</p></a>" : string.Empty)}}
    </div>
    <details class="card trg"><summary><strong>Deterministic triggers and API routes</strong></summary>
    <ul style="margin-top:14px">
      <li>Passport number starting FAKE: document authenticity fails. NOCHIP: no chip. BADCHIP: chip data altered (Passive Authentication fails). REVOKED: Document Signer revoked. FOREIGN: CSCA not in the trust store (unverifiable). LOST: SLTD match.</li>
      <li>Surname containing WATCH: possible match on the national watchlist. SANCTION: match on the sanctions list. PEP: commercial PEP match (supplemental: never more than a possible match). POST /screening/v1/watchlist {"surname": "..."} adds a surname for re-screening tests.</li>
      <li>Face capture reference containing spoof: liveness fails; lowmatch: face match 0.82; nomatch: face match fails; lowquality: capture quality 0.35; inject: injection attack detected; noinject: the provider returns no injection outcome (recorded as not checked). otherperson: on a renewed passport, the home country does not link it to the previous holder. Duplicate profiles are found by identical name, date of birth and nationality at the same home service.</li>
      <li>National register for workflow HTTP steps (ADR-042, synthetic): POST /national/v1/{country}/history, /entry-fee, /free-movement and /arrival-card with {"applicationNumber","nationality"}.</li>
      <li>National ETA or eVisa system (ADR-033 R2): GET /national/v1/{country}/authorisations/{number}; POST /national/v1/{country}/authorisations/{number}/revoke {"reason","status":"revoked|suspended"} sends a signed revocation to the node.</li>
      <li>Destination identity provider (ADR-034): the link on a first-time visitor's application opens /identity/{id}; POST /identity/v1/sessions/{id}/complete?outcome=passed|review|failed completes it without the page.</li>
      <li>Card bureau (ADR-035): home services submit physical card orders to POST /print/v1/{country}/orders and poll GET /print/v1/orders/{id}; /print/{id} shows the card and moves the order on; POST /print/v1/orders/{id}/complete?status=printed|dispatched|delivered|failed does it without the page.</li>
      <li>Border and carrier feeds: POST /border/v1/{country}/crossings {"documentNumber","issuingCountry","direction":"Entry|Exit","at","eventId","correctsEventId","reversal"}, POST /carrier/v1/{country}/events and /carrier/v1/{country}/bookings. Repeating an eventId shows idempotent ingestion.</li>
      <li>Financial document file name containing payslip, unknown, badmath, dup, gap, fx, edited, stale or lowfunds: the matching extraction or validation issue. Open banking returns bank-verified data.</li>
    </ul>
    </details>
    """), "text/html"));

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

// Demo data: status, and a manual re-run (idempotent: existing demo travellers are skipped).
app.MapGet("/seed", (DemoSeeder seeder, DemoSeedOptions seed) => Results.Content(Html.Page("Demo data", $"""
    <p>Status: {WebUtility.HtmlEncode(seeder.LastRunStatus)}</p>
    <p>{(!seed.Enabled ? "Demo data is off (Simulator__Seed__Enabled)."
        : seed.AtStartup ? $"{seed.Travellers} synthetic travellers (demo01@travellers.vnti.test and on) are created through the home's public APIs at start-up. Their sign-in details are on the traveller portal's sign-in page."
        : $"The {seed.Travellers} synthetic travellers (demo01@travellers.vnti.test and on) are not created at start-up on this stack (VNTI_DEMO_TRAVELLERS). The button creates them now, which takes a few minutes; their password is in secrets/credentials.txt.")}</p>
    <form method="post" action="/seed/v1/demo"><button>{(seed.AtStartup ? "Run again" : "Create them now")}</button></form>
    """), "text/html"));
app.MapPost("/seed/v1/demo", async (DemoSeeder seeder, DemoSeedOptions seed, CancellationToken ct) =>
{
    if (!seed.Enabled || string.IsNullOrEmpty(seed.TravellerPassword))
    {
        return Results.Conflict(new { error = "demo data is off" });
    }

    var seeded = await seeder.RunAsync(ct);
    return Results.Ok(new { seeded, status = seeder.LastRunStatus });
});

// KYC: document authenticity, chip PA, liveness, face match and injection detection, as two
// registered simulated providers (query "provider"). Liveness, matching and injection detection are
// separate outcomes (FR-BIO-003, 008).
app.MapPost("/kyc/v1/verifications", async (KycRequest request, string? provider, SimulatorState state, SyntheticChipIssuer chips, CivilRegisterOptions registerOptions, ICivilRegisterStore registerStore, CivilRegisterLog registerLog, TimeProvider time, CancellationToken ct) =>
{
    if (state.IsDown("kyc"))
    {
        return Results.StatusCode(503);
    }

    var number = request.DocumentNumber.ToUpperInvariant();
    var face = request.FaceToken.ToLowerInvariant();
    var chip = number.StartsWith("NOCHIP", StringComparison.Ordinal) ? "NotPresent" : "Read";
    var reference = $"kyc-{Guid.NewGuid():N}"[..20];
    var quality = face.Contains("lowquality", StringComparison.Ordinal) ? 0.35m : 0.93m;
    // ADR-050: a passport of the register's country must match a person on its civil register.
    var registered = await CivilRegisterCheck.CheckAsync(registerOptions, registerStore, request, DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime), ct);
    if (registered is not null)
    {
        registerLog.Add(new RegisterCheck(Guid.CreateVersion7(), time.GetUtcNow(), request, registered.Passed, registered.Detail ?? registered.Reason));
    }

    var authentic = registered?.Passed ?? !number.StartsWith("FAKE", StringComparison.Ordinal);
    var evidence = new List<object>
    {
        new { kind = "DocumentAuthenticity", outcome = authentic ? "Passed" : "Failed", confidence = authentic ? 0.98m : 0.12m, reference = registered is null ? reference : $"{reference} {registered.Reason}", method = registered is null ? "document-image-and-mrz" : "civil-registry-lookup", reasonCode = authentic ? null : registered?.ReasonCode ?? "document-rejected" },
        new { kind = "Liveness", outcome = face.Contains("spoof", StringComparison.Ordinal) ? "Failed" : "Passed", confidence = face.Contains("spoof", StringComparison.Ordinal) ? 0.08m : 0.99m, reference, modality = "face", method = "passive-liveness", quality },
        new
        {
            kind = "FaceMatch",
            outcome = face.Contains("nomatch", StringComparison.Ordinal) ? "Failed" : "Passed",
            confidence = face.Contains("nomatch", StringComparison.Ordinal) ? 0.31m : face.Contains("lowmatch", StringComparison.Ordinal) ? 0.82m : 0.97m,
            reference,
            modality = "face",
            method = registered is { HasPhoto: true } ? "1:1 against civil register photo (simulated)" : "1:1 against chip image",
            quality,
        },
    };
    if (!face.Contains("noinject", StringComparison.Ordinal))
    {
        evidence.Add(new { kind = "InjectionDetection", outcome = face.Contains("inject", StringComparison.Ordinal) ? "Failed" : "Passed", confidence = face.Contains("inject", StringComparison.Ordinal) ? 0.9m : 0.02m, reference, method = "virtual-camera-and-deepfake-detection" });
    }

    // Fingerprint and iris (FR-BIO-002): a capture reference containing "nomatch" fails, "lowquality" is a poor sample.
    foreach (var capture in request.AdditionalCaptures ?? [])
    {
        var token = capture.Token.ToLowerInvariant();
        var kind = capture.Modality switch { "fingerprint" => "FingerprintMatch", "iris" => "IrisMatch", _ => null };
        if (kind is not null)
        {
            evidence.Add(new
            {
                kind,
                outcome = token.Contains("nomatch", StringComparison.Ordinal) ? "Failed" : "Passed",
                confidence = token.Contains("nomatch", StringComparison.Ordinal) ? 0.18m : 0.96m,
                reference,
                modality = capture.Modality,
                method = "1:1 against the provider's reference capture",
                quality = token.Contains("lowquality", StringComparison.Ordinal) ? 0.31m : 0.9m,
            });
        }
    }

    // Identity continuity (FR-ID-011, ADR-030): the home country's records link the new passport to the previous
    // one. A face reference containing "otherperson" is a different person.
    if (request.PreviousDocument is not null)
    {
        var other = face.Contains("otherperson", StringComparison.Ordinal);
        evidence.Add(new { kind = "IdentityContinuity", outcome = other ? "Failed" : "Passed", confidence = other ? 0.05m : 0.98m, reference, method = "national identity record links both passports" });
    }

    // ADR-076: the pictures of the check. A person on the civil register with a photo has that one; the others are drawn.
    var anotherPerson = face.Contains("nomatch", StringComparison.Ordinal) || face.Contains("otherperson", StringComparison.Ordinal);
    var registeredPhoto = registered is { Passed: true, HasPhoto: true, PersonId: { } personId } ? (await registerStore.PhotoAsync(personId, ct))?.Photo : null;
    var live = anotherPerson || registeredPhoto is null ? SyntheticPortrait.Selfie(number, request.FaceToken, anotherPerson) : registeredPhoto;

    // The chip read stands in for the native app's NFC read (FR-ID-015); VNTI verifies it, not the provider.
    var chipData = chip == "NotPresent" ? null : chips.Issue(request.IssuingCountry, number, request.Surname, request.GivenNames, request.DateOfBirth, face);
    return Results.Ok(new { provider = provider ?? "simulator-kyc", chipStatus = chip == "NotPresent" ? chip : "Read", evidence, chip = chipData, photos = new { passport = registeredPhoto ?? SyntheticPortrait.Passport(number), live } });
});

// Synthetic CSCA certificates and CRLs, as a participating government would supply them (FR-ID-016).
// ADR-050: plus the CSCA certificates and CRLs uploaded to the civil register's PKD page.
app.MapGet("/chip/v1/trust-material", async (SyntheticChipIssuer chips, CivilRegisterOptions registerOptions, ICivilRegisterStore registerStore, CancellationToken ct) =>
    Results.Ok(chips.TrustMaterial().Concat(await CivilRegisterEndpoints.TrustMaterialAsync(registerOptions, registerStore, ct))));

// ADR-057: a synthetic PKD download point, so the home service's PKD sources can be shown pulling. The same CSCAs and CRLs as
// /chip/v1/trust-material (synthetic issuers and the civil register's uploads), as LDIF and PEM, and the synthetic CSCAs as a
// signed CSCA Master List. Public material only.
app.MapGet("/pkd/v1/download.ldif", async (SyntheticChipIssuer chips, CivilRegisterOptions registerOptions, ICivilRegisterStore registerStore, CancellationToken ct) =>
{
    var ldif = new StringBuilder("version: 1\n\n");
    var n = 0;
    foreach (var m in chips.TrustMaterial().Concat(await CivilRegisterEndpoints.TrustMaterialAsync(registerOptions, registerStore, ct)))
    {
        n++;
        ldif.Append(CultureInfo.InvariantCulture, $"dn: cn=csca-{n},o=csca,c={m.IssuingCountry},dc=data,dc=download,dc=pkd,dc=simulator\nobjectClass: top\nobjectClass: pkdCsca\ncACertificate;binary:: {m.Certificate}\n");
        if (m.Crl is not null)
        {
            ldif.Append(CultureInfo.InvariantCulture, $"certificateRevocationList;binary:: {m.Crl}\n");
        }

        ldif.Append('\n');
    }

    return Results.Text(ldif.ToString(), "text/plain");
});
app.MapGet("/pkd/v1/download.pem", async (SyntheticChipIssuer chips, CivilRegisterOptions registerOptions, ICivilRegisterStore registerStore, CancellationToken ct) =>
{
    var pem = new StringBuilder();
    foreach (var m in chips.TrustMaterial().Concat(await CivilRegisterEndpoints.TrustMaterialAsync(registerOptions, registerStore, ct)))
    {
        pem.Append(System.Security.Cryptography.PemEncoding.WriteString("CERTIFICATE", Convert.FromBase64String(m.Certificate))).Append('\n');
        if (m.Crl is not null)
        {
            pem.Append(System.Security.Cryptography.PemEncoding.WriteString("X509 CRL", Convert.FromBase64String(m.Crl))).Append('\n');
        }
    }

    return Results.Text(pem.ToString(), "application/x-pem-file");
});
app.MapGet("/pkd/v1/masterlist.ml", (SyntheticChipIssuer chips) => Results.File(chips.MasterList(), "application/pkcs7-mime", "synthetic-csca-masterlist.ml"));

// Financial document intelligence and open banking (FR-FIN): synthetic extraction only.
app.MapPost("/financial/v1/documents", (FinancialDocumentRequest request, SimulatorState state) =>
    state.IsDown("financial") ? Results.StatusCode(503) : Results.Ok(SyntheticFinancialProvider.Analyse(request)));
app.MapPost("/financial/v1/open-banking", (OpenBankingRequest request, SimulatorState state) =>
    state.IsDown("financial") ? Results.StatusCode(503) : Results.Ok(SyntheticFinancialProvider.OpenBanking(request)));

app.MapPost("/screening/v1/checks", async (ScreeningRequest request, HttpRequest http, SimulatorState state, ChecksState checks, IChecksStore store, CancellationToken ct) =>
{
    // Three synthetic sources: the UN sanctions list (shared), the asking country's national watchlist and a commercial
    // PEP feed. Entries come from the Checks page (/checks); the old surname shortcuts still work. Switching "screening"
    // off, for every country or for the asking one, takes the official sources down.
    var country = CheckLists.CountryOf(http);
    var officialDown = state.IsDown("screening") || checks.IsDown(country, ChecksState.Screening);
    var surname = request.Surname.ToUpperInvariant();
    var attributes = $"name={request.GivenNames} {request.Surname}; dob={request.DateOfBirth:yyyy-MM-dd}; nationality={request.Nationality}";
    var entries = await store.WatchAsync(ct);
    var listed = CheckMatcher.Match(entries, country, request.GivenNames, request.Surname, request.DateOfBirth);
    var sanctionsVersion = CheckMatcher.Edition(entries, null, "2026-12-01").Edition;
    var hits = new List<object>();
    if (!officialDown && (surname.Contains("SANCTION", StringComparison.Ordinal) || listed.Any(e => e.Country is null)))
    {
        var entry = listed.FirstOrDefault(e => e.Country is null);
        hits.Add(new { source = "sim-sanctions", sourceKind = "Official", listVersion = sanctionsVersion, matchType = entry?.Decision == CheckLists.Review ? "possibleMatch" : "match", confidence = 0.97m, matchAttributes = attributes });
    }

    var watchlistBase = state.WatchlistAdditions.IsEmpty ? "2026-12-10" : $"2026-12-10+{state.WatchlistAdditions.Count}";
    var watchlistVersion = country is null ? watchlistBase : CheckMatcher.Edition(entries, country, watchlistBase).Edition;
    var national = listed.FirstOrDefault(e => e.Country is not null);
    if (!officialDown && (surname.Contains("WATCH", StringComparison.Ordinal) || state.WatchlistAdditions.ContainsKey(request.Surname) || national is not null))
    {
        hits.Add(new { source = "sim-national-watchlist", sourceKind = "Official", listVersion = watchlistVersion, matchType = national?.Decision == CheckLists.Match ? "match" : "possibleMatch", confidence = national?.Decision == CheckLists.Match ? 0.95m : 0.71m, matchAttributes = $"name={request.Surname}; dob={request.DateOfBirth:yyyy-MM-dd}" });
    }

    if (surname.Contains("PEP", StringComparison.Ordinal))
    {
        hits.Add(new { source = "sim-commercial-pep", sourceKind = "Commercial", listVersion = "2026-12-12", matchType = "match", confidence = 0.88m, matchAttributes = attributes });
    }

    var reference = $"scr-{Guid.NewGuid():N}"[..20];
    checks.Log(new CheckLogEntry(DateTimeOffset.UtcNow, country, ChecksState.Screening, request.Surname, officialDown ? "unavailable" : hits.Count == 0 ? "clear" : $"{hits.Count} hit(s)", reference));
    return Results.Ok(new
    {
        reference,
        sources = new object[]
        {
            new { source = "sim-sanctions", kind = "Official", listVersion = officialDown ? null : sanctionsVersion, available = !officialDown },
            new { source = "sim-national-watchlist", kind = "Official", listVersion = officialDown ? null : watchlistVersion, available = !officialDown },
            new { source = "sim-commercial-pep", kind = "Commercial", listVersion = "2026-12-12", available = true },
        },
        hits,
    });
});

// Adds a surname to the synthetic national watchlist, so a later re-screening finds a new possible match.
app.MapPost("/screening/v1/watchlist", (WatchlistAddition addition, SimulatorState state) =>
{
    state.WatchlistAdditions[addition.Surname.Trim()] = DateTimeOffset.UtcNow;
    return Results.Ok(new { listed = addition.Surname.Trim(), count = state.WatchlistAdditions.Count });
});

// Simulated national border system (FR-INT-002): keeps the latest revision of each authorisation.
app.MapPut("/border/v1/authorisations/{number}", (string number, BorderRecord record, SimulatorState state) =>
{
    if (state.IsDown("border"))
    {
        return Results.StatusCode(503);
    }

    if (record.AuthorisationNumber != number)
    {
        return Results.BadRequest();
    }

    var kept = state.BorderAuthorisations.AddOrUpdate(number, record, (_, existing) => record.Revision > existing.Revision ? record : existing);
    return Results.Ok(new { reference = $"border-{number}-r{kept.Revision}", revision = kept.Revision });
});
app.MapGet("/border/v1/authorisations/{number}", (string number, SimulatorState state) =>
    state.BorderAuthorisations.TryGetValue(number, out var record) ? Results.Ok(record) : Results.NotFound());

app.MapPost("/sltd/v1/checks", async (SltdRequest request, HttpRequest http, SimulatorState state, ChecksState checks, IChecksStore store, CancellationToken ct) =>
{
    // One shared SLTD (as INTERPOL's), queried by each country through its own NCB. Documents come from the Checks page;
    // a number starting with LOST is still reported stolen.
    var country = CheckLists.CountryOf(http);
    if (state.IsDown("sltd") || checks.IsDown(country, ChecksState.Sltd))
    {
        checks.Log(new CheckLogEntry(DateTimeOffset.UtcNow, country, ChecksState.Sltd, SimUi.Mask(request.DocumentNumber), "unavailable", null));
        return Results.StatusCode(503);
    }

    var stolen = CheckMatcher.Stolen(await store.StolenAsync(ct), request.IssuingCountry, request.DocumentNumber);
    var result = stolen is not null || request.DocumentNumber.ToUpperInvariant().StartsWith("LOST", StringComparison.Ordinal) ? "match" : "clear";
    var reference = $"sltd-{Guid.NewGuid():N}"[..20];
    checks.Log(new CheckLogEntry(DateTimeOffset.UtcNow, country, ChecksState.Sltd, $"{request.IssuingCountry} {SimUi.Mask(request.DocumentNumber)}", stolen is null ? result : $"{result} ({stolen.Status})", reference));
    return Results.Ok(new { reference, result });
});

// Payments: hosted checkout page plus signed webhook to the merchant node.
app.MapPost("/payments/v1/checkouts", (CheckoutRequest request, SimulatorState state, SimulatorOptions settings) =>
{
    var id = $"chk_{Guid.NewGuid():N}";
    state.Checkouts[id] = new CheckoutRecord(id, request.OrderId, request.Amount, request.Currency, request.Description, request.ReturnUrl, request.WebhookUrl, request.Merchant);
    return Results.Ok(new { checkoutId = id, checkoutUrl = $"{settings.PublicBaseUrl.TrimEnd('/')}/pay/{id}" });
});

app.MapGet("/payments", (SimulatorState state) => Results.Content(CheckoutPage.List(state), "text/html"));
app.MapGet("/pay/{id}", (string id, SimulatorState state) =>
    state.Checkouts.TryGetValue(id, out var checkout) ? Results.Content(CheckoutPage.Render(checkout), "text/html") : Results.NotFound());

app.MapPost("/pay/{id}", async (string id, HttpRequest http, SimulatorState state, SimulatorOptions settings, IHttpClientFactory clients) =>
{
    // A second post (back button, double click) does not complete the checkout twice.
    if (state.Checkouts.TryGetValue(id, out var existing) && existing.Status != "open")
    {
        return Results.Redirect(Payments.ReturnAddress(existing));
    }

    var form = await http.ReadFormAsync();
    var result = await Payments.CompleteAsync(id, form["outcome"] == "paid", state, settings, clients, json);
    return result.Checkout is null ? Results.NotFound() : Results.Redirect(Payments.ReturnAddress(result.Checkout));
}).DisableAntiforgery();

app.MapPost("/payments/v1/checkouts/{id}/complete", async (string id, string outcome, bool? webhook, SimulatorState state, SimulatorOptions settings, IHttpClientFactory clients) =>
{
    var result = await Payments.CompleteAsync(id, outcome == "paid", state, settings, clients, json, webhook ?? true);
    return result.Checkout is null ? Results.NotFound() : Results.Ok(new { status = result.Checkout.Status, webhookStatus = result.WebhookStatus });
});

// The provider's settlement view of one merchant, for reconciliation (FR-PAY-009).
app.MapGet("/payments/v1/settlements", (string merchant, DateTimeOffset from, DateTimeOffset to, SimulatorState state) =>
    state.IsDown("payments")
        ? Results.StatusCode(503)
        : Results.Ok(state.Checkouts.Values
            .Where(c => c.Merchant == merchant && c.CreatedAt >= from && c.CreatedAt < to)
            .Select(c => new { c.CheckoutId, c.OrderId, c.Status, c.Amount, c.Currency, c.ChargedBack })));

app.MapPost("/payments/v1/checkouts/{id}/dispute", (string id, string outcome, SimulatorState state, SimulatorOptions settings, IHttpClientFactory clients) =>
    Payments.DisputeAsync(id, outcome, state, settings, clients, json));

// Simulated national ETA or eVisa system (ADR-033 R2): registers linked authorisations, and revokes one
// with a signed callback to the destination's node.
app.MapPut("/national/v1/{country}/authorisations/{number}", (string country, string number, NationalRecord record, SimulatorState state) =>
{
    if (state.IsDown("national"))
    {
        return Results.StatusCode(503);
    }

    if (record.AuthorisationNumber != number)
    {
        return Results.BadRequest();
    }

    var key = $"{country.ToUpperInvariant()}/{number}";
    var kept = state.NationalAuthorisations.AddOrUpdate(key, record, (_, existing) => record.Revision > existing.Revision ? record : existing);
    return Results.Ok(new { reference = NationalSystem.Reference(country, number), revision = kept.Revision });
});
app.MapGet("/national/v1/{country}/authorisations/{number}", (string country, string number, SimulatorState state) =>
    state.NationalAuthorisations.TryGetValue($"{country.ToUpperInvariant()}/{number}", out var record) ? Results.Ok(record) : Results.NotFound());
app.MapPost("/national/v1/{country}/authorisations/{number}/revoke", (string country, string number, NationalRevokeRequest request, SimulatorState state, SimulatorOptions settings, IHttpClientFactory clients) =>
    NationalSystem.RevokeAsync(country, number, request, state, settings, clients, json));

// Simulated national register lookups for the country seed packs' HTTP steps (ADR-042). Synthetic answers.
app.MapPost("/national/v1/{country}/history", (string country, NationalCaseRequest request, SimulatorState state) =>
    state.IsDown("national") ? Results.StatusCode(503) : Results.Ok(NationalRegister.History(country, request)));
app.MapPost("/national/v1/{country}/entry-fee", (string country, NationalCaseRequest request, SimulatorState state) =>
    state.IsDown("national") ? Results.StatusCode(503) : Results.Ok(NationalRegister.EntryFee(country, request)));
app.MapPost("/national/v1/{country}/free-movement", (string country, NationalCaseRequest request, SimulatorState state) =>
    state.IsDown("national") ? Results.StatusCode(503) : Results.Ok(NationalRegister.FreeMovement(country, request)));
app.MapPost("/national/v1/{country}/arrival-card", (string country, NationalCaseRequest request, SimulatorState state) =>
    state.IsDown("national") ? Results.StatusCode(503) : Results.Ok(NationalRegister.ArrivalCard(country, request)));
// ADR-093: unpaid fines, asked when a trip arrives if the country's settings say so.
app.MapPost("/national/v1/{country}/fines/unpaid", (string country, NationalFinesRequest request, SimulatorState state) =>
    state.IsDown("national") ? Results.StatusCode(503) : Results.Ok(NationalRegister.UnpaidFines(country, request)));

// Destination identity provider (ADR-034): sessions for first-time visitors, results signed to the node.
app.MapPost("/identity/v1/{country}/sessions", (string country, IdentitySessionStart request, SimulatorState state, SimulatorOptions settings) =>
    IdentitySessions.Start(country, request, state, settings));
app.MapGet("/identity", () => Results.Content(IdentitySessions.List(), "text/html"));
app.MapGet("/identity/{id}", (string id, [Microsoft.AspNetCore.Mvc.FromQuery(Name = "return")] string? returnTo) => IdentitySessions.Page(id, returnTo));
app.MapPost("/identity/{id}", async (string id, HttpRequest http, SimulatorOptions settings, IHttpClientFactory clients) =>
{
    var form = await http.ReadFormAsync();
    var returnTo = IdentitySessions.SafeReturn(form["return"].ToString());
    var (session, status) = await IdentitySessions.CompleteAsync(id, form["outcome"].ToString(), settings, clients, json);
    if (session is null && IdentitySessions.Sessions.TryGetValue(id, out var done))
    {
        // Already completed (second click, back button): show the result again, send nothing.
        return Results.Content(IdentitySessions.ResultPage(done, null, returnTo), "text/html");
    }

    return session is null
        ? Results.NotFound()
        : Results.Content(IdentitySessions.ResultPage(session, status, returnTo), "text/html");
}).DisableAntiforgery();
app.MapPost("/identity/v1/sessions/{id}/complete", async (string id, string outcome, SimulatorOptions settings, IHttpClientFactory clients) =>
{
    var (session, status) = await IdentitySessions.CompleteAsync(id, outcome, settings, clients, json);
    return session is null ? Results.NotFound() : Results.Ok(new { status = session.Status, callbackStatus = status });
});

// Home identity check as a hosted capture (Ahmad 22 December 2026): the traveller portal sends the traveller here and gets
// back a capture reference, which the home service then checks with /kyc/v1/verifications.
app.MapGet("/capture", (string? country, [Microsoft.AspNetCore.Mvc.FromQuery(Name = "return")] string? returnTo) =>
    Results.Content(HostedCapture.Page(country, IdentitySessions.SafeReturn(returnTo), register), "text/html"));
app.MapPost("/capture", async (HttpRequest http) =>
{
    var form = await http.ReadFormAsync();
    return HostedCapture.Complete(form["outcome"].ToString(), IdentitySessions.SafeReturn(form["return"].ToString()));
}).DisableAntiforgery();

// National border system and carrier feeds (FR-MOV), signed to the node.
app.MapPost("/print/v1/{country}/orders", (string country, PrintOrderRequest request, SimulatorState state) => CardPrint.Submit(country, request, state));
app.MapGet("/print/v1/orders/{id}", (string id, SimulatorState state) => CardPrint.Status(id, state));
app.MapPost("/print/v1/orders/{id}/complete", (string id, string status) => CardPrint.Complete(id, status));
// ADR-061: residence permit registers of the member countries (synthetic).
ResidencePermits.Seed(DateOnly.FromDateTime(DateTime.UtcNow));
app.MapPost("/residence/v1/{country}/check", (string country, ResidencePermitQueryBody query, SimulatorState state) => ResidencePermits.Check(country, query, state));
app.MapGet("/residence/{country}", (string country) => ResidencePermits.List(country));
app.MapPost("/residence/{country}", async (string country, HttpRequest http) => ResidencePermits.Add(country, await http.ReadFormAsync()));
app.MapPost("/residence/{country}/revoke", async (string country, HttpRequest http) => ResidencePermits.Revoke(country, (await http.ReadFormAsync())["number"].ToString()));
app.MapGet("/print", () => CardPrint.List());
app.MapGet("/google-wallet/save/{token}", (string token) => GoogleWallet.Save(token));
app.MapGet("/print/{id}", (string id) => CardPrint.Page(id));
app.MapPost("/print/{id}", async (string id, HttpRequest http) =>
{
    var form = await http.ReadFormAsync();
    CardPrint.Complete(id, form["status"].ToString());
    return Results.Redirect($"/print/{Uri.EscapeDataString(id)}");
});

app.MapPost("/border/v1/{country}/crossings", (string country, CrossingRequest request, SimulatorOptions settings, IHttpClientFactory clients) =>
    MovementFeeds.CrossingAsync(country, request, settings, clients, json));
app.MapPost("/carrier/v1/{country}/events", (string country, AirlineRequest request, SimulatorOptions settings, IHttpClientFactory clients) =>
    MovementFeeds.AirlineAsync(country, request, settings, clients, json));
app.MapPost("/carrier/v1/{country}/bookings", (string country, BookingRequest request, SimulatorOptions settings, IHttpClientFactory clients) =>
    MovementFeeds.BookingAsync(country, request, settings, clients, json));

// Notifications mailbox.
app.MapPost("/notifications/v1/messages", (MailRequest request, SimulatorState state) =>
{
    if (state.IsDown("notifications"))
    {
        return Results.StatusCode(503);
    }

    state.Mailbox.Enqueue(new MailMessage(DateTimeOffset.UtcNow, request.To, request.Subject, request.Body));
    return Results.Accepted();
});
app.MapGet("/notifications/v1/messages", (string? to, SimulatorState state) =>
    Results.Ok(state.Mailbox.Where(m => to is null || string.Equals(m.To, to, StringComparison.OrdinalIgnoreCase)).Reverse()));
app.MapGet("/mailbox", (SimulatorState state) =>
{
    var rows = string.Join('\n', state.Mailbox.Reverse().Take(200).Select(m =>
        $"<tr><td>{m.SentAt:yyyy-MM-dd HH:mm:ss}</td><td>{WebUtility.HtmlEncode(m.To)}</td><td>{WebUtility.HtmlEncode(m.Subject)}</td><td>{WebUtility.HtmlEncode(m.Body)}</td></tr>"));
    return Results.Content(Html.Page("Notification mailbox", $"<p><a href=\"/mailbox\">Refresh</a></p><table><tr><th>Sent (UTC)</th><th>To</th><th>Subject</th><th>Body</th></tr>{rows}</table>"), "text/html");
});

// Outage switches, to show that unavailable never means clear.
app.MapGet("/outages", (SimulatorState state) =>
{
    var items = string.Join('\n', Services.Switchable.Select(s =>
        $"<li>{s}: {(state.IsDown(s) ? "DOWN" : "up")} <form method=\"post\" action=\"/outages/{s}\" style=\"display:inline\"><button>{(state.IsDown(s) ? "Restore" : "Take down")}</button></form></li>"));
    return Results.Content(Html.Page("Provider outages", $"<ul>{items}</ul>"), "text/html");
});
app.MapPost("/outages/{service}", (string service, SimulatorState state) =>
{
    state.Outages[service] = !state.IsDown(service);
    return Results.Redirect("/outages");
}).DisableAntiforgery();

// Relying party: signs a client assertion, gets a node token, checks a document.
app.MapGet("/verifier", (SimulatorOptions settings) =>
{
    var clients = string.Join('\n', settings.Verifiers.Select(v => $"<option value=\"{v.ClientId}\">{WebUtility.HtmlEncode(v.Name)} ({v.ClaimSet}, destination {v.Country})</option>"));
    return Results.Content(Html.Page("Verification (carrier or border)", $"""
        <form method="post" action="/verifier">
          <label>Relying party <select name="clientId">{clients}</select></label>
          <label>Passport number <input name="documentNumber" required></label>
          <label>Issuing state (3 letters) <input name="issuingCountry" required maxlength="3"></label>
          <button>Check authorisation</button>
        </form>
        """), "text/html");
});
app.MapPost("/verifier", async (HttpRequest http, SimulatorOptions settings, SimulatorState state, IHttpClientFactory clients) =>
{
    var form = await http.ReadFormAsync();
    var result = await Verification.CheckAsync(settings, state, clients, form["clientId"].ToString(), form["documentNumber"].ToString(), form["issuingCountry"].ToString());
    return Results.Content(Html.Page("Verification result", $"<pre>{WebUtility.HtmlEncode(result)}</pre><p><a href=\"/verifier\">Check another</a></p>"), "text/html");
}).DisableAntiforgery();
app.MapPost("/verifier/v1/check", async (VerifierCheckRequest request, SimulatorOptions settings, SimulatorState state, IHttpClientFactory clients) =>
    Results.Content(await Verification.CheckAsync(settings, state, clients, request.ClientId, request.DocumentNumber, request.IssuingCountry), "application/json"));

await app.RunAsync();

