namespace Vnti.Core.Domain.Authorisations;

/// <summary>
/// A pre-authorised OpenID4VCI 1.0 credential offer for one authorisation (ADR-026). Only hashes of the
/// pre-authorised code and of the access token are stored. One offer is redeemable once; issuing replaces it
/// with a fresh offer so the traveller can add the credential to another device.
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
    public virtual string? AccessTokenHash { get; set; }
    public virtual DateTimeOffset? AccessTokenExpiresAt { get; set; }
    public virtual DateTimeOffset? CredentialIssuedAt { get; set; }
    public virtual string? HolderKeyThumbprint { get; set; }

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

/// <summary>A c_nonce from the OpenID4VCI nonce endpoint: single use, short-lived, stored as a hash.</summary>
public class WalletNonce
{
    public virtual Guid Id { get; protected set; }
    public virtual string NonceHash { get; protected set; } = string.Empty;
    public virtual DateTimeOffset ExpiresAt { get; protected set; }
    public virtual DateTimeOffset? UsedAt { get; set; }

    protected WalletNonce()
    {
    }

    public static WalletNonce Create(Guid id, string nonceHash, DateTimeOffset expiresAt) => new()
    {
        Id = id,
        NonceHash = nonceHash,
        ExpiresAt = expiresAt,
    };
}
