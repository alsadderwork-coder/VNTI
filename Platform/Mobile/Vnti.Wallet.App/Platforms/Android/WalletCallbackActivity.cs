using Android.App;
using Android.Content;
using Android.Content.PM;

namespace Vnti.Wallet.App;

/// <summary>
/// Receives the OpenID4VCI authorisation response (vnti://oid4vci/callback) for MAUI's WebAuthenticator. A
/// custom scheme can be claimed by another app (ADR-026 A27); PKCE and the DPoP-bound code limit what an app
/// that intercepts it can do (ADR-027).
/// </summary>
[Activity(NoHistory = true, LaunchMode = LaunchMode.SingleTop, Exported = true)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "vnti", DataHost = "oid4vci")]
public class WalletCallbackActivity : WebAuthenticatorCallbackActivity
{
}
