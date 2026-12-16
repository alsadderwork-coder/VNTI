namespace Vnti.Wallet.Core;

/// <summary>A wallet flow failure with a protocol error code (an issuer's or verifier's code where one was returned).</summary>
public sealed class WalletException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
