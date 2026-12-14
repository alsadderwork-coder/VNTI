using Microsoft.AspNetCore.Mvc;
using Vnti.OpsConsole.Components;
using Vnti.OpsConsole.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents();
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient<HubSession>(client =>
    client.BaseAddress = new Uri(builder.Configuration["Hub:BaseUrl"] ?? "http://localhost:5100"));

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
app.MapPost("/login", async ([FromForm] string email, [FromForm] string password, HubSession session, CancellationToken ct) =>
{
    var error = await session.SignInAsync(email, password, ct);
    return error is null ? Results.LocalRedirect("/") : Results.LocalRedirect($"/login?error={Uri.EscapeDataString(error)}");
});
app.MapPost("/logout", (IFormCollection form, HubSession session) =>
{
    session.SignOut();
    return Results.LocalRedirect("/login");
});
app.MapPost("/duplicates/{id:guid}/resolve", async (Guid id, [FromForm] string decision, [FromForm] string reason, HubSession session, CancellationToken ct) =>
{
    try
    {
        await session.PostAsync($"/api/platform/duplicates/{id}/resolve", new { duplicate = decision == "duplicate", reason }, ct);
        return Results.LocalRedirect("/?resolved=1");
    }
    catch (HubApiException ex)
    {
        return Results.LocalRedirect($"/?error={Uri.EscapeDataString(ex.Message)}");
    }
});

app.MapPost("/data-requests/{id:guid}/decide", async (Guid id, [FromForm] string decision, [FromForm] string note, HubSession session, CancellationToken ct) =>
{
    try
    {
        await session.PostAsync($"/api/platform/data-requests/{id}/decide", new { approve = decision == "approve", note }, ct);
        return Results.LocalRedirect("/data-requests?decided=1");
    }
    catch (HubApiException ex)
    {
        return Results.LocalRedirect($"/data-requests?error={Uri.EscapeDataString(ex.Message)}");
    }
});

app.MapRazorComponents<App>();

await app.RunAsync();
