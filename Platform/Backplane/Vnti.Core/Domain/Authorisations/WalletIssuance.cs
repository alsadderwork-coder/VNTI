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

/// <summary>
/// One OpenID4VP presentation request a registered verifier asked this node to run (FR-CRE-007, 008, 011).
/// The state is stored as a hash and answers once; the verified outcome is stored protected and is purged
/// with the request after a day.
/// </summary>
public class PresentationSession
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string VerifierClientId { get; protected set; } = string.Empty;
    public virtual string ClaimSet { get; protected set; } = string.Empty;
    public virtual string StateHash { get; protected set; } = string.Empty;
    public virtual string Nonce { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset ExpiresAt { get; protected set; }
    public virtual DateTimeOffset? RespondedAt { get; set; }

    /// <summary>pending, completed or failed.</summary>
    public virtual string Status { get; set; } = string.Empty;
    public virtual string? Error { get; set; }
    public virtual string? OutcomeProtected { get; set; }

    protected PresentationSession()
    {
    }

    public static PresentationSession Create(Guid id, string verifierClientId, string claimSet, string stateHash, string nonce, DateTimeOffset now, DateTimeOffset expiresAt) => new()
    {
        Id = id,
        VerifierClientId = verifierClientId,
        ClaimSet = claimSet,
        StateHash = stateHash,
        Nonce = nonce,
        CreatedAt = now,
        ExpiresAt = expiresAt,
        Status = "pending",
    };
}
