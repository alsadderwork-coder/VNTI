namespace Vnti.Core.Domain.Entities;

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
