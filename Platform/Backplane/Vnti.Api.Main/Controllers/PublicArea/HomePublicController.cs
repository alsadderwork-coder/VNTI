using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Messaging;
using Vnti.Di;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Api.Main.Controllers.PublicArea;

[ApiController]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class HomePublicController : ControllerBase
{
    // FR-CRE-012: carrier fallbacks are public, and served by the home so they stay readable when a node is down.
    [HttpGet("/carrier-policies")]
    [AllowAnonymous]
    [UnitOfWork]
    public async Task<IResult> CarrierPolicies([FromServices] SvcCatalogue svc, CancellationToken ct) =>
        Results.Ok(await svc.CarrierPoliciesAsync(ct));

    // ADR-028: participation tier, nationality code and fast-track lanes of each country; public.
    [HttpGet("/country-profiles")]
    [AllowAnonymous]
    [UnitOfWork]
    public async Task<IResult> CountryProfiles([FromServices] SvcCatalogue svc, CancellationToken ct) =>
        Results.Ok((await svc.CountryProfilesAsync(ct)).Select(p => p with { Cities = null }));

    // ADR-098: the cities each member keeps for the address form, by ICAO alpha-3 code; public, apart from the profiles because only that form needs them.
    [HttpGet("/cities")]
    [AllowAnonymous]
    [UnitOfWork]
    public async Task<IResult> Cities([FromServices] SvcCatalogue svc, CancellationToken ct) =>
        Results.Ok(await svc.CitiesAsync(ct));

    // ADR-027: the credential issuers of the participating countries and their pinned credential CAs, for wallets
    // that do not pin them in their build (the pilot app). Public data; the issuer URLs come from configuration.
    [HttpGet("/wallet/trust-anchors")]
    [AllowAnonymous]
    public IResult GetWalletTrustAnchors([FromServices] IConfiguration configuration, [FromServices] Vnti.Infra.Security.Tokens.ICertificateRoots roots) =>
        Results.Ok(new
        {
            issuers = configuration.GetSection("Wallet:CredentialIssuers").GetChildren()
                .Select(c => new
                {
                    country = c.Key.ToUpperInvariant(),
                    credentialIssuer = c.Value!.TrimEnd('/'),
                    certificates = roots.For(c.Key.ToUpperInvariant(), Vnti.Infra.Security.Tokens.CertificatePurposeNames.Credential).Select(r => Convert.ToBase64String(r.RawData)).ToList(),
                })
                .Where(i => i.certificates.Count > 0)
                .ToList(),
        });

    // ADR-027 decision 7: the home service as wallet provider. Anonymous: the device proves itself with key attestation.
    [HttpPost("/wallet/provider/challenge")]
    [AllowAnonymous]
    [EnableRateLimiting(DependencyRegister.SignInRateLimit)]
    public IResult PostProviderChallenge([FromServices] SvcWalletProvider svc)
    {
        var http = HttpContext;
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { challenge = svc.Challenge() });
    }

    [HttpPost("/wallet/provider/attestations")]
    [AllowAnonymous]
    [EnableRateLimiting(DependencyRegister.SignInRateLimit)]
    public async Task<IResult> Attest([FromBody] WalletAttestationRequest request, [FromServices] SvcWalletProvider svc, CancellationToken ct)
    {
        var http = HttpContext;
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(await svc.AttestAsync(request, ct));
    }

    // ADR-073: the shared traveller home page content from the operator, as this country shows it; 204 before any.
    [HttpGet("/shared-content")]
    [AllowAnonymous]
    [UnitOfWork]
    public async Task<IResult> SharedContent([FromServices] SvcSharedContentCopy svc, CancellationToken ct) =>
        await svc.ForPortalAsync(ct) is { } content ? Results.Ok(content) : Results.NoContent();

    // Public catalogue mirror.
    [HttpGet("/catalogue")]
    [AllowAnonymous]
    [UnitOfWork]
    public async Task<IResult> ListCurrent([FromServices] SvcCatalogue svc, CancellationToken ct) =>
        Results.Ok(await svc.ListCurrentAsync(ct));

    // ADR-037: each destination node's key for sealed answers, with its root-signed entry so the app can check it,
    // and whether this country sends answers sealed only. Public data.
    [HttpGet("/answer-keys")]
    [AllowAnonymous]
    public IResult GetAnswerKeys([FromServices] HomeSettings settings, [FromServices] IMemberDirectory directory) =>
        Results.Ok(new
        {
            sealedAnswers = settings.SealedAnswers,
            keys = directory.Nodes().Select(Deployments.CountryOf).OfType<string>().Select(directory.AnswerKeyFor).OfType<AnswerKey>()
                .Select(k => new { country = k.Country, keyId = k.KeyId, jwk = System.Text.Json.Nodes.JsonNode.Parse(k.Jwk), signedEntry = k.SignedEntry }),
        });
}
