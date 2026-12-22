namespace Vnti.Core.Domain.Enums;

/// <summary>The kinds of database store (data-isolation-strategy.md section 2); Operator added by ADR-073.</summary>
public enum StoreKind
{
    Home,
    Vault,
    Node,

    /// <summary>ADR-073: the operator's payment ledger, settlement statements and shared content. No traveller data.</summary>
    Operator,
}
