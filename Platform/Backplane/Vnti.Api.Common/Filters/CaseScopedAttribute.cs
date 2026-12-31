using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services.Security;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Applications;

namespace Vnti.Api.Common.Filters;

/// <summary>
/// ADR-095: every action whose address names an application (<c>applications/{id}</c>) is open only for the kinds of cases
/// the person may see, and an action that decides only for the kinds they may decide. A case of the other kind answers as if
/// it did not exist. A unit test keeps the attribute on every controller with such an address.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
public sealed class CaseScopedAttribute : Attribute, IAsyncActionFilter
{
    public const string Address = "applications/{id:guid}";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.ActionDescriptor.AttributeRouteInfo?.Template?.Contains(Address, StringComparison.OrdinalIgnoreCase) == true
            && Guid.TryParse(context.RouteData.Values["id"] as string, out var id))
        {
            var services = context.HttpContext.RequestServices;
            // Only the nationality: loading the case here would put it in the session before the action locks it.
            var nationality = await services.GetRequiredService<UnitOfWork>().Session.Query<DestinationApplication>().Where(a => a.Id == id).Select(a => a.Nationality).SingleOrDefaultAsync(context.HttpContext.RequestAborted);
            if (nationality is not null)
            {
                var permission = (context.ActionDescriptor as ControllerActionDescriptor)?.MethodInfo.GetCustomAttributes(typeof(RequiredPermissionAttribute), false).OfType<RequiredPermissionAttribute>().FirstOrDefault();
                services.GetRequiredService<CaseAccess>().Require(nationality, permission?.Permission == Permissions.ApplicationsDecide);
            }
        }

        await next();
    }
}
