namespace Vnti.Infrastructure.Web;

/// <summary>Endpoint metadata naming the permission an endpoint needs. Checked by the guard coverage test.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false)]
public sealed class RequiredPermissionAttribute(string permission) : Attribute
{
    public string Permission { get; } = permission;
}
