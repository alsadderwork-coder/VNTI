namespace Vnti.Core.Domain.Entities;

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
