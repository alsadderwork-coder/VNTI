using Microsoft.AspNetCore.Http;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Services.Audit;

namespace Vnti.Api.Common;

/// <summary>Writes the audit record for a denied request (SRS AT-015: denied and logged).</summary>
public static class AccessDenial
{
    public static Task AuditAsync(HttpContext context, string action, string reason)
    {
        var audit = context.RequestServices.GetService(typeof(ISvcAudit)) as ISvcAudit
            ?? throw new InvalidOperationException("ISvcAudit is not registered.");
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
