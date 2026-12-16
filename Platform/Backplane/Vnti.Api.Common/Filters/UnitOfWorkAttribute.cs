using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Api.Common.Federation;
using Vnti.Infra.NHibernate;

namespace Vnti.Api.Common.Filters;

/// <summary>
/// Transaction boundary of a controller action, as WithUnitOfWork is for minimal endpoints: after the action
/// returns, every unit of work the request used is committed (also for a 4xx result, as before). An unhandled
/// exception skips the commit and the scope disposal rolls back.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class UnitOfWorkAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executed = await next();
        if (executed.Exception is not null && !executed.ExceptionHandled)
        {
            return;
        }

        var services = context.HttpContext.RequestServices;
        var aborted = context.HttpContext.RequestAborted;
        await services.GetRequiredService<UnitOfWork>().CommitAsync(aborted);
        if (services.GetKeyedService<UnitOfWork>(MessageDispatcher.VaultStoreKey) is { } vault)
        {
            await vault.CommitAsync(aborted);
        }
    }
}
