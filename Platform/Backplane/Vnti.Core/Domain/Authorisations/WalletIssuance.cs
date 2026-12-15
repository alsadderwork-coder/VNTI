namespace Vnti.Core.Domain.Authorisations;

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

    /// <summary>ADR-027: the client id the request was signed under (x509_hash prefix); the Key Binding audience. Null for an unsigned request.</summary>
    public virtual string? AudienceClientId { get; set; }

    /// <summary>The signed request object the wallet fetches by request_uri.</summary>
    public virtual string? RequestObject { get; set; }

    /// <summary>The request's ephemeral ECDH-ES private key (PKCS#8, protected); purged with the request.</summary>
    public virtual string? EncryptionKeyProtected { get; set; }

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

/// <summary>
/// One run of the OpenID4VCI authorisation code flow (HAIP 1.0 section 4): the pushed authorisation request,
/// the traveller's sign-in at the home service, and the code. Hashes only for request URI, codes and states.
/// </summary>
public class WalletAuthorization
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string RequestUriHash { get; protected set; } = string.Empty;
    public virtual string ClientId { get; protected set; } = string.Empty;
    public virtual string RedirectUri { get; protected set; } = string.Empty;
    public virtual string CodeChallenge { get; protected set; } = string.Empty;
    public virtual string? State { get; protected set; }

    /// <summary>The offer named by issuer_state, when the flow started from one.</summary>
    public virtual Guid? OfferId { get; protected set; }

    /// <summary>The DPoP key the wallet used at PAR (RFC 9449 section 10); the token request must use the same.</summary>
    public virtual string? DpopThumbprint { get; protected set; }

    /// <summary>Key storage level the wallet attestation asserted (for example iso_18045_high, or software).</summary>
    public virtual string? WalletKeyStorage { get; protected set; }

    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset ExpiresAt { get; protected set; }

    /// <summary>Hash of the state sent to the home service sign-in, which comes back in the home service's assertion.</summary>
    public virtual string? HomeStateHash { get; set; }

    /// <summary>The traveller's home country named in the pushed request; its traveller service signs the traveller in (ADR-031).</summary>
    public virtual string? HomeCountry { get; set; }

    public virtual string? SubjectId { get; set; }
    public virtual Guid? AuthorisationId { get; set; }
    public virtual string? CodeHash { get; set; }
    public virtual DateTimeOffset? CodeExpiresAt { get; set; }
    public virtual DateTimeOffset? RedeemedAt { get; set; }

    protected WalletAuthorization()
    {
    }

    public static WalletAuthorization Create(Guid id, string requestUriHash, string clientId, string redirectUri, string codeChallenge, string? state, Guid? offerId, string? dpopThumbprint, string? walletKeyStorage, DateTimeOffset now, DateTimeOffset expiresAt) => new()
    {
        Id = id,
        RequestUriHash = requestUriHash,
        ClientId = clientId,
        RedirectUri = redirectUri,
        CodeChallenge = codeChallenge,
        State = state,
        OfferId = offerId,
        DpopThumbprint = dpopThumbprint,
        WalletKeyStorage = walletKeyStorage,
        CreatedAt = now,
        ExpiresAt = expiresAt,
    };
}

/// <summary>A DPoP-bound access token for the credential endpoint (RFC 9449), from either grant. Stored as a hash.</summary>
public class WalletAccessToken
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string TokenHash { get; protected set; } = string.Empty;
    public virtual Guid AuthorisationId { get; protected set; }
    public virtual Guid? OfferId { get; protected set; }
    public virtual string? ClientId { get; protected set; }
    public virtual string DpopThumbprint { get; protected set; } = string.Empty;
    public virtual DateTimeOffset ExpiresAt { get; protected set; }
    public virtual DateTimeOffset? CredentialIssuedAt { get; set; }
    public virtual string? HolderKeyThumbprint { get; set; }

    /// <summary>Key storage of the holder key from its key attestation (OpenID4VCI Appendix D); null without one.</summary>
    public virtual string? HolderKeyStorage { get; set; }

    protected WalletAccessToken()
    {
    }

    public static WalletAccessToken Create(Guid id, string tokenHash, Guid authorisationId, Guid? offerId, string? clientId, string dpopThumbprint, DateTimeOffset expiresAt) => new()
    {
        Id = id,
        TokenHash = tokenHash,
        AuthorisationId = authorisationId,
        OfferId = offerId,
        ClientId = clientId,
        DpopThumbprint = dpopThumbprint,
        ExpiresAt = expiresAt,
    };
}
