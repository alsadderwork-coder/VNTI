using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Core.Domain.Enums;

namespace Vnti.Api.Common.Mvc;

/// <summary>
/// MVC controllers in AMAN's shape (ADR-045). Every controller names the process and deployment kind that serve it
/// with [VntiDeployment]; the feature provider keeps only those of this process, so one assembly can hold home and
/// node controllers. JSON, problem responses and binding match the minimal API conventions the routes had before.
/// </summary>
public static class MvcRegistration
{
    public static IMvcBuilder AddVntiControllers(this IServiceCollection services, StoreKind store, VntiHost host, params Assembly[] assemblies)
    {
        var builder = services.AddControllers(options =>
            {
                // Nullable reference types are not "required": the services validate their input, as before.
                options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
            })
            .AddJsonOptions(json => json.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .ConfigureApiBehaviorOptions(api =>
            {
                api.SuppressConsumesConstraintForFormFileParameters = true;
                api.SuppressMapClientErrors = true;
                api.InvalidModelStateResponseFactory = context => new ObjectResult(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "bad-request",
                    Detail = "the request could not be read",
                    Extensions = { ["code"] = "bad-request", ["traceId"] = context.HttpContext.TraceIdentifier },
                })
                {
                    StatusCode = StatusCodes.Status400BadRequest,
                    ContentTypes = { "application/problem+json" },
                };
            })
            .ConfigureApplicationPartManager(parts =>
            {
                foreach (var assembly in assemblies.Append(typeof(MvcRegistration).Assembly).Distinct())
                {
                    if (!parts.ApplicationParts.OfType<AssemblyPart>().Any(p => p.Assembly == assembly))
                    {
                        parts.ApplicationParts.Add(new AssemblyPart(assembly));
                    }
                }

                parts.FeatureProviders.Add(new DeploymentControllerFilter(store, host));
            });
        return builder;
    }

    /// <summary>Removes every controller that does not declare this process and deployment kind.</summary>
    private sealed class DeploymentControllerFilter(StoreKind store, VntiHost host) : IApplicationFeatureProvider<ControllerFeature>
    {
        public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
        {
            foreach (var controller in feature.Controllers.ToList())
            {
                var served = controller.GetCustomAttributes<VntiDeploymentAttribute>(inherit: false)
                    .Any(a => a.Host == host && a.Store == store);
                if (!served)
                {
                    feature.Controllers.Remove(controller);
                }
            }
        }
    }
}
