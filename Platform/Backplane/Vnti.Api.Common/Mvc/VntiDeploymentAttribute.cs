using Vnti.Core.Domain.Enums;

namespace Vnti.Api.Common.Mvc;

/// <summary>
/// Which process (Main or Integration) of which deployment kind (home or node) serves a controller (ADR-044,
/// ADR-045). A controller without this attribute is never served; the controller feature provider drops it.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class VntiDeploymentAttribute(VntiHost host, StoreKind store) : Attribute
{
    public VntiHost Host { get; } = host;

    public StoreKind Store { get; } = store;
}
