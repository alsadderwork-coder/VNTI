using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Settings;
using Vnti.Infra.Settings;

namespace Vnti.Api.Common.Controllers;

[ApiController]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class PublicBrandingController : ControllerBase
{
    [HttpGet("/settings/v1/branding")]
    [AllowAnonymous]
    [UnitOfWork]
    public async Task<IResult> Active([FromServices] SvcCountrySettings svc, CancellationToken ct)
    {
        var (body, version) = await svc.ActiveAsync(ct);
        // OP item 1: the country's time zone too, so the portals show date ranges in its local days.
        var branding = body.Branding is null ? null : body.Branding with { TimeZone = body.CaseHandling?.TimeZone };
        // The settings are edited at the country's node; its home service has the colours and the title from the node's country profile, so
        // the traveller portal looks like the officer portal of the same country (Ahmad, 24 December 2026).
        if (HttpContext.RequestServices.GetService(typeof(HomeSettings)) is HomeSettings home
            && HttpContext.RequestServices.GetService(typeof(SvcCatalogue)) is SvcCatalogue catalogue
            && await catalogue.ProfileAsync(home.Country, ct) is { } profile)
        {
            branding ??= new BrandingSettings();
            if (profile.Colours is { } colours)
            {
                branding = branding with { Primary = colours.Primary, Accent = colours.Accent, Sidebar = colours.Sidebar };
            }

            if (profile.Title is { } title)
            {
                branding = branding with { Title = title.En, TitleAr = title.Ar };
            }
        }

        return Results.Ok(new { version, branding });
    }
}
