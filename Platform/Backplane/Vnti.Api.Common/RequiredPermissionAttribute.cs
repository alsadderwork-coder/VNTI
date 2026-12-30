using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Applications;

namespace Vnti.Api.Common;

/// <summary>
/// The permission an action needs. As endpoint metadata it is checked by the guard coverage test; as an MVC
/// authorization filter it answers 401 without a signed-in caller and 403 (audited as permission.denied) when the
/// caller's token does not carry the permission. Minimal API endpoints get the same check from RequirePermission.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false)]
public sealed class RequiredPermissionAttribute(string permission) : Attribute, IAsyncAuthorizationFilter
{
    public string Permission { get; } = permission;

    /// <summary>ADR-094: another permission that opens the action too; what it allows is then decided by the service.</summary>
    public string? Or { get; init; }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        if (http.User.Identity?.IsAuthenticated != true)
        {
            context.Result = new StatusCodeResult(StatusCodes.Status401Unauthorized);
            return;
        }

        if (!Permissions.Opens(Permission, http.User.Holds) && !(Or is { } other && Permissions.Opens(other, http.User.Holds)))
        {
            await AccessDenial.AuditAsync(http, "permission.denied", $"missing permission '{Permission}'");
            context.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
            return;
        }

        // ADR-095: the services of this request see only the kinds of cases the person may see.
        http.RequestServices.GetService<CaseAccess>()?.LimitTo(http.User.Holds);
    }
}
