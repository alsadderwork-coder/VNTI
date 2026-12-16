namespace Vnti.Core.Domain.Enums;

/// <summary>Who an account belongs to. Travellers live in the home vault, officers in their country's node, platform staff in the home.</summary>
public enum AccountKind
{
    Traveller,
    Officer,
    Platform,
}
