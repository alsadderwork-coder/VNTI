namespace Vnti.Core.Domain.Shared;

/// <summary>The three kinds of database store (data-isolation-strategy.md section 2).</summary>
public enum StoreKind
{
    Home,
    Vault,
    Node,
}
