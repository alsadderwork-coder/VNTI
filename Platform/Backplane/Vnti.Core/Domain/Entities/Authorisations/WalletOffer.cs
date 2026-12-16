namespace Vnti.Core.Domain.Entities;

/// <summary>
/// An OpenID4VCI 1.0 credential offer for one authorisation (ADR-026, ADR-027). It carries a pre-authorised
/// code (with a transaction code when shown on another device) and an issuer_state for the authorisation code
/// flow; only hashes are stored. One offer is redeemable once; issuing replaces it with a fresh offer so the
/// traveller can add the credential to another device.
/// </summary>
public class WalletOffer
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid AuthorisationId { get; protected set; }
    public virtual string CodeHash { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset ExpiresAt { get; protected set; }
    public virtual DateTimeOffset? RedeemedAt { get; set; }
    public virtual DateTimeOffset? CredentialIssuedAt { get; set; }

    /// <summary>Hash of the transaction code sent to the traveller by email (OpenID4VCI 1.0 section 4.1.1); null when none is required.</summary>
    public virtual string? TxCodeHash { get; set; }

    /// <summary>Wrong transaction codes so far; the offer is withdrawn at the limit.</summary>
    public virtual int TxCodeAttempts { get; set; }

    /// <summary>Hash of the issuer_state of the authorisation code grant.</summary>
    public virtual string? IssuerStateHash { get; set; }

    /// <summary>Set when a newer offer replaces this one or the authorisation stops being active.</summary>
    public virtual DateTimeOffset? WithdrawnAt { get; set; }

    protected WalletOffer()
    {
    }

    public static WalletOffer Create(Guid id, Guid authorisationId, string codeHash, DateTimeOffset now, DateTimeOffset expiresAt) => new()
    {
        Id = id,
        AuthorisationId = authorisationId,
        CodeHash = codeHash,
        CreatedAt = now,
        ExpiresAt = expiresAt,
    };
}
