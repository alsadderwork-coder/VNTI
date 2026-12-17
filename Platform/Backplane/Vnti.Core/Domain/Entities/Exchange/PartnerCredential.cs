namespace Vnti.Core.Domain.Entities;

/// <summary>
/// The credential another member country gave this one (ADR-047), and the token it currently buys. Secret, TOTP key and
/// token are stored encrypted and never shown again. Only the node asks for tokens, with this row locked, so each
/// one-time code is used in one place.
/// </summary>
public class PartnerCredential
{
    /// <summary>The country that granted access.</summary>
    public virtual string Id { get; protected set; } = string.Empty;
    public virtual int Version { get; protected set; }
    public virtual string ClientId { get; protected set; } = string.Empty;
    public virtual string SecretProtected { get; protected set; } = string.Empty;
    public virtual string TotpKeyProtected { get; protected set; } = string.Empty;
    public virtual string SavedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset SavedAt { get; protected set; }

    public virtual string? TokenProtected { get; set; }
    public virtual DateTimeOffset? TokenExpiresAt { get; set; }

    /// <summary>The time step of the last code sent; the next request waits for a newer one.</summary>
    public virtual long? TotpLastStep { get; set; }
    public virtual DateTimeOffset? LastTokenAt { get; set; }
    public virtual string? LastProblem { get; set; }
    public virtual DateTimeOffset? LastProblemAt { get; set; }
    public virtual int Failures { get; set; }
    public virtual DateTimeOffset? RetryAt { get; set; }

    protected PartnerCredential()
    {
    }

    public static PartnerCredential Create(string country) => new() { Id = country };

    /// <summary>Stores a new credential and forgets everything the old one led to.</summary>
    public virtual void Replace(string clientId, string secretProtected, string totpKeyProtected, string actor, DateTimeOffset now)
    {
        ClientId = clientId;
        SecretProtected = secretProtected;
        TotpKeyProtected = totpKeyProtected;
        SavedBy = actor;
        SavedAt = now;
        TokenProtected = null;
        TokenExpiresAt = null;
        TotpLastStep = null;
        LastProblem = null;
        LastProblemAt = null;
        Failures = 0;
        RetryAt = null;
    }
}
