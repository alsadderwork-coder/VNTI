using Microsoft.AspNetCore.Http;
using Vnti.Application.Audit;
using Vnti.Domain.Audit;

namespace Vnti.Infrastructure.Web;

/// <summary>Writes the audit record for a denied request (SRS AT-015: denied and logged).</summary>
internal static class AccessDenial
{
    public static Task AuditAsync(HttpContext context, string action, string reason)
    {
        var audit = context.RequestServices.GetService(typeof(IAuditTrail)) as IAuditTrail
            ?? throw new InvalidOperationException("IAuditTrail is not registered.");
        var actor = context.User.Identity?.IsAuthenticated == true
            ? context.User.FindFirst("sub")?.Value ?? "unknown"
            : "anonymous";
        return audit.AppendAsync(
            new AuditEntry(
                ActorId: actor,
                Action: action,
                Outcome: AuditOutcomes.Denied,
                TargetType: "endpoint",
                TargetId: $"{context.Request.Method} {context.Request.Path}",
                Reason: reason,
                CorrelationId: context.TraceIdentifier),
            context.RequestAborted);
    }
}
