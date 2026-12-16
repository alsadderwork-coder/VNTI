using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Core.Domain.Common;
using Vnti.Core.Services.Security;

namespace Vnti.Api.Common.Filters;

/// <summary>
/// Controllers under api/countries/{countryCode}: the route must address the caller's own country (the node's,
/// as UseNodeCountryContext already checked the token). 401 without a country context, 403 and an audit record
/// (country.route-mismatch) otherwise. Runs before the action's permission check, as the group filter did.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
public sealed class CountryScopedAttribute : Attribute, IAsyncAuthorizationFilter
{
    public const string RoutePrefix = "api/countries/{countryCode}";

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        var accessor = http.RequestServices.GetRequiredService<ICountryContextAccessor>();
        if (accessor.Current is null)
        {
            context.Result = new StatusCodeResult(StatusCodes.Status401Unauthorized);
            return;
        }

        var routeValue = context.RouteData.Values["countryCode"] as string;
        if (!CountryCode.TryParse(routeValue, out var routeCountry) || routeCountry != accessor.Current.Country)
        {
            await AccessDenial.AuditAsync(http, "country.route-mismatch", $"route country '{routeValue}' is not the caller's country");
            context.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
        }
    }
}
