using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Vnti.Core.Services.Security;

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

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        if (http.User.Identity?.IsAuthenticated != true)
        {
            context.Result = new StatusCodeResult(StatusCodes.Status401Unauthorized);
            return;
        }

        if (!http.User.FindAll(VntiClaims.Permission).Any(c => c.Value == Permission))
        {
            await AccessDenial.AuditAsync(http, "permission.denied", $"missing permission '{Permission}'");
            context.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
        }
    }
}
