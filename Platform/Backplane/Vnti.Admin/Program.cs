using Microsoft.AspNetCore.Mvc;
using Vnti.Admin.Components;
using Vnti.Admin.Services;

if (Vnti.Admin.Commands.AdminCommands.IsCommand(args))
{
    return await Vnti.Admin.Commands.AdminCommands.RunAsync(args);
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents();
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient<HomeSession>(client =>
    client.BaseAddress = new Uri(builder.Configuration["Home:BaseUrl"] ?? "http://localhost:5101"));

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error", createScopeForErrors: true);
}

app.Use(async (context, next) =>
{
    context.Response.Headers.XFrameOptions = "DENY";
    context.Response.Headers["Referrer-Policy"] = "same-origin";
    await next();
});
app.UseAntiforgery();

// Form posts go to endpoints (antiforgery is validated for form-bound minimal APIs), pages only render.
app.MapPost("/login", async ([FromForm] string email, [FromForm] string password, HomeSession session, CancellationToken ct) =>
{
    var error = await session.SignInAsync(email, password, ct);
    return error is null ? Results.LocalRedirect("/") : Results.LocalRedirect($"/login?error={Uri.EscapeDataString(error)}");
});
app.MapPost("/logout", (IFormCollection form, HomeSession session) =>
{
    session.SignOut();
    return Results.LocalRedirect("/login");
});
app.MapPost("/duplicates/{id:guid}/resolve", async (Guid id, [FromForm] string decision, [FromForm] string reason, HomeSession session, CancellationToken ct) =>
{
    try
    {
        await session.PostAsync($"/api/platform/duplicates/{id}/resolve", new { duplicate = decision == "duplicate", reason }, ct);
        return Results.LocalRedirect("/?resolved=1");
    }
    catch (HomeApiException ex)
    {
        return Results.LocalRedirect($"/?error={Uri.EscapeDataString(ex.Message)}");
    }
});

app.MapPost("/continuity/{id:guid}/decide", async (Guid id, [FromForm] string decision, [FromForm] string note, HomeSession session, CancellationToken ct) =>
{
    try
    {
        await session.PostAsync($"/api/platform/continuity/{id}/decide", new { approve = decision == "approve", note }, ct);
        return Results.LocalRedirect("/continuity?decided=1");
    }
    catch (HomeApiException ex)
    {
        return Results.LocalRedirect($"/continuity?error={Uri.EscapeDataString(ex.Message)}");
    }
});

app.MapPost("/data-requests/{id:guid}/decide", async (Guid id, [FromForm] string decision, [FromForm] string note, HomeSession session, CancellationToken ct) =>
{
    try
    {
        await session.PostAsync($"/api/platform/data-requests/{id}/decide", new { approve = decision == "approve", note }, ct);
        return Results.LocalRedirect("/data-requests?decided=1");
    }
    catch (HomeApiException ex)
    {
        return Results.LocalRedirect($"/data-requests?error={Uri.EscapeDataString(ex.Message)}");
    }
});

app.MapPost("/accept-invitation", async ([FromForm] string email, [FromForm] string code, [FromForm] string password, [FromForm] string confirm, HomeSession session, CancellationToken ct) =>
{
    var error = password != confirm ? "The passwords do not match." : await session.AcceptInvitationAsync(email, code, password, ct);
    return error is null ? Results.LocalRedirect("/login?accepted=1") : Results.LocalRedirect($"/accept-invitation?error={Uri.EscapeDataString(error)}");
});

// Platform administrators: trust store (FR-ID-016) and staff (FR-ADM-002). The Home enforces the permissions.
static async Task<IResult> Act(string back, string done, Func<Task> call)
{
    try
    {
        await call();
        return Results.LocalRedirect($"{back}?done={Uri.EscapeDataString(done)}");
    }
    catch (HomeApiException ex)
    {
        return Results.LocalRedirect($"{back}?error={Uri.EscapeDataString(ex.Message)}");
    }
}

// Accepts PEM or bare base64 DER and returns base64 DER.
static string Der(string text) => string.Concat(text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("-----", StringComparison.Ordinal)));

app.MapPost("/trust-store/import", ([FromForm] string issuingCountry, [FromForm] string source, [FromForm] string certificate, HomeSession session, CancellationToken ct) =>
    Act("/trust-store", "Imported. A second administrator must approve it.", () => session.PostAsync("/api/platform/trust-anchors", new { issuingCountry = issuingCountry.Trim().ToUpperInvariant(), certificate = Der(certificate), source }, ct)));
app.MapPost("/trust-store/{id:guid}/approve", (Guid id, IFormCollection form, HomeSession session, CancellationToken ct) =>
    Act("/trust-store", "Approved. Passive Authentication now uses this CSCA.", () => session.PostAsync($"/api/platform/trust-anchors/{id}/approve", new { }, ct)));
app.MapPost("/trust-store/{id:guid}/withdraw", (Guid id, [FromForm] string reason, HomeSession session, CancellationToken ct) =>
    Act("/trust-store", "Withdrawn.", () => session.PostAsync($"/api/platform/trust-anchors/{id}/withdraw", new { reason }, ct)));
app.MapPost("/trust-store/{id:guid}/crl", (Guid id, [FromForm] string crl, HomeSession session, CancellationToken ct) =>
    Act("/trust-store", "CRL verified and imported.", () => session.PostAsync($"/api/platform/trust-anchors/{id}/crl", new { crl = Der(crl) }, ct)));

app.MapPost("/staff/invite", ([FromForm] string email, [FromForm] string displayName, [FromForm] string role, HomeSession session, CancellationToken ct) =>
    Act("/staff", $"Invitation sent to {email}.", () => session.PostAsync("/api/platform/users", new { email, displayName, role }, ct)));
app.MapPost("/staff/{id:guid}/role", (Guid id, [FromForm] string role, [FromForm] string reason, HomeSession session, CancellationToken ct) =>
    Act("/staff", "Role changed.", () => session.PostAsync($"/api/platform/users/{id}/role", new { role, reason }, ct)));
app.MapPost("/staff/{id:guid}/active", (Guid id, [FromForm] bool active, [FromForm] string reason, HomeSession session, CancellationToken ct) =>
    Act("/staff", active ? "Reactivated." : "Deactivated.", () => session.PostAsync($"/api/platform/users/{id}/active", new { active, reason }, ct)));
app.MapPost("/staff/{id:guid}/unlock", (Guid id, IFormCollection form, HomeSession session, CancellationToken ct) =>
    Act("/staff", "Unlocked.", () => session.PostAsync($"/api/platform/users/{id}/unlock", new { }, ct)));
app.MapPost("/staff/{id:guid}/reinvite", (Guid id, IFormCollection form, HomeSession session, CancellationToken ct) =>
    Act("/staff", "A new invitation code was sent.", () => session.PostAsync($"/api/platform/users/{id}/reinvite", new { }, ct)));

app.MapStaticAssets();
app.MapRazorComponents<App>();

await app.RunAsync();
return 0;
