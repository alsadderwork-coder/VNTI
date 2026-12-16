namespace Vnti.Core.Domain.Entities;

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
