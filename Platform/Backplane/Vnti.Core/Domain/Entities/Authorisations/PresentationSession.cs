namespace Vnti.Core.Domain.Entities;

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
