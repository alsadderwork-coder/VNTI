using Android.App;
using Android.Runtime;

namespace Vnti.Wallet.App;

#if DEBUG
// Debug builds talk to the local pilot stack over plain http (WalletOptions.AllowHttp); release builds do not.
[Application(UsesCleartextTraffic = true)]
#else
[Application]
#endif
public class MainApplication(IntPtr handle, JniHandleOwnership ownership) : MauiApplication(handle, ownership)
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
