using System.Text.Json;
using Vnti.Core.Services;
using Vnti.Core.Services.Providers;
using Vnti.Mrtd;

namespace Vnti.Infra.Security.Chip;

/// <summary>What the phone sends to the chip for the home service (base64).</summary>
public sealed record ChipChallengeView(string Token, string? ActiveAuthenticationChallenge, ChipAuthenticationChallengeView? ChipAuthentication, DateTimeOffset ExpiresAt);

public sealed record ChipAuthenticationChallengeView(string Protocol, int? KeyId, string EphemeralPublicKey, string Command);

/// <summary>Outcome of the clone check: Passed, Failed or NotChecked, with what was run.</summary>
public sealed record ChipAuthenticityResult(string Outcome, string Detail, bool ActiveAuthentication, bool ChipAuthentication);

/// <summary>
/// ADR-063 (walkthrough item 7): the home service is the terminal for Active Authentication and Chip Authentication
/// (Doc 9303 Part 11, section 6). It issues the challenge and the Chip Authentication key agreement from DG14/DG15,
/// keeps the session secret only inside a token sealed with its own field key, and verifies the relayed answers.
/// The phone never holds anything that would let it answer for a chip it does not have.
/// </summary>
public sealed class ChipAuthenticityTerminal(FieldProtector protector, TimeProvider timeProvider)
{
    public const int MaxDataGroupBase64 = 8 * 1024;
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    public ChipChallengeView Challenge(Guid accountId, string? dg14Base64, string? dg15Base64)
    {
        var dg14 = Decode(dg14Base64, "dg14");
        var dg15 = Decode(dg15Base64, "dg15");
        if (dg14 is null && dg15 is null)
        {
            throw ServiceProblemException.Invalid("chip", "send DG14 or DG15: this chip offers no authenticity check");
        }

        ChipSecurityInfos? infos;
        try
        {
            infos = dg14 is null ? null : ChipSecurityInfos.FromDg14(dg14);
            _ = dg15 is null ? null : ChipPublicKey.FromDg15(dg15);
        }
        catch (ChipException e)
        {
            throw ServiceProblemException.Invalid("chip", e.Message);
        }

        var nonce = dg15 is null ? null : System.Security.Cryptography.RandomNumberGenerator.GetBytes(ChipAuthenticity.ChallengeLength);
        ChipAuthenticationChallengeView? ca = null;
        TokenState.CaState? caState = null;
        if (infos is { ChipAuthentication: [var option, ..] })
        {
            var (challenge, secret) = ChipAuthenticity.Prepare(option);
            ca = new(challenge.Protocol, challenge.KeyId, Convert.ToBase64String(challenge.EphemeralPublicKey), Convert.ToBase64String(challenge.ProtectedCommand));
            caState = new(option.Cipher!.Value.ToString(), Convert.ToBase64String(secret), Sha(dg14!));
        }

        var expires = timeProvider.GetUtcNow().Add(Lifetime);
        var state = new TokenState(accountId, expires, nonce is null ? null : Convert.ToBase64String(nonce), dg15 is null ? null : Sha(dg15), caState);
        return new(protector.Protect(JsonSerializer.Serialize(state)), nonce is null ? null : Convert.ToBase64String(nonce), ca, expires);
    }

    /// <summary>
    /// Runs after Passive Authentication passed, with the data groups it covered. Failed when an answer does not verify
    /// (the chip is a copy or the answer was not from this chip); NotChecked when the chip has no DG14/DG15 or the app
    /// did not relay a challenge.
    /// </summary>
    public ChipAuthenticityResult Check(Guid accountId, ChipReadData chip, IReadOnlyDictionary<int, byte[]> groups)
    {
        groups.TryGetValue(14, out var dg14);
        groups.TryGetValue(15, out var dg15);
        if (dg14 is null && dg15 is null)
        {
            return new(nameof(Core.Domain.Enums.EvidenceOutcome.NotChecked), "the chip offers no Active or Chip Authentication", false, false);
        }

        if (chip.AuthenticityToken is not { Length: > 0 } token)
        {
            return new(nameof(Core.Domain.Enums.EvidenceOutcome.NotChecked), "the app did not run the chip's authenticity check", false, false);
        }

        TokenState? state;
        try
        {
            state = JsonSerializer.Deserialize<TokenState>(protector.Unprotect(token));
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or JsonException or FormatException)
        {
            throw ServiceProblemException.Invalid("chip", "the chip challenge is not valid");
        }

        if (state is null || state.AccountId != accountId || state.ExpiresAt < timeProvider.GetUtcNow())
        {
            throw ServiceProblemException.Invalid("chip", "the chip challenge has expired: read the chip again");
        }

        var details = new List<string>();
        var failed = false;
        var aaRun = false;
        var caRun = false;
        if (dg15 is not null && state.Challenge is { } challenge)
        {
            aaRun = true;
            var signature = Decode(chip.ActiveAuthenticationSignature, "activeAuthenticationSignature");
            string detail;
            var ok = signature is not null && Sha(dg15) == state.Dg15Hash
                && ChipAuthenticity.VerifyActiveAuthentication(ChipPublicKey.FromDg15(dg15), dg14 is null ? null : ChipSecurityInfos.FromDg14(dg14).ActiveAuthenticationAlgorithm, Convert.FromBase64String(challenge), signature, out detail)
                || Fail(signature is null ? "no Active Authentication answer" : "the Active Authentication signature does not verify", out detail);
            failed |= !ok;
            details.Add($"active authentication {(ok ? "passed" : "failed")}: {detail}");
        }

        if (dg14 is not null && state.ChipAuthentication is { } ca)
        {
            caRun = true;
            var response = Decode(chip.ChipAuthenticationResponse, "chipAuthenticationResponse");
            string detail;
            var ok = Sha(dg14) == ca.Dg14Hash && response is not null
                && ChipAuthenticity.VerifyChipAuthentication(Enum.Parse<SmCipher>(ca.Cipher), Convert.FromBase64String(ca.Secret), response, out detail)
                || Fail(response is null ? "no Chip Authentication answer" : "the chip did not answer under the agreed keys", out detail);
            failed |= !ok;
            details.Add($"chip authentication {(ok ? "passed" : "failed")}: {detail}");
        }

        if (!aaRun && !caRun)
        {
            return new(nameof(Core.Domain.Enums.EvidenceOutcome.NotChecked), "no challenge applies to this chip's data groups", false, false);
        }

        return new(failed ? nameof(Core.Domain.Enums.EvidenceOutcome.Failed) : nameof(Core.Domain.Enums.EvidenceOutcome.Passed), string.Join("; ", details), aaRun, caRun);

        static bool Fail(string reason, out string detail)
        {
            detail = reason;
            return false;
        }
    }

    private static byte[]? Decode(string? base64, string field)
    {
        if (base64 is null)
        {
            return null;
        }

        if (base64.Length > MaxDataGroupBase64)
        {
            throw ServiceProblemException.Invalid("chip", $"{field} is too long");
        }

        try
        {
            return Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            throw ServiceProblemException.Invalid("chip", $"{field} is not base64");
        }
    }

    private static string Sha(byte[] data) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));

    private sealed record TokenState(Guid AccountId, DateTimeOffset ExpiresAt, string? Challenge, string? Dg15Hash, TokenState.CaState? ChipAuthentication)
    {
        public sealed record CaState(string Cipher, string Secret, string Dg14Hash);
    }
}
