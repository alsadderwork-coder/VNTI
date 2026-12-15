using BarcodeScanning;
using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Pages;

/// <summary>Scans a QR code holding a credential offer or a presentation request (ML Kit on Android, on device).</summary>
public sealed class ScanPage : ContentPage
{
    private readonly CameraView _camera = new() { BarcodeSymbologies = BarcodeFormats.QRCode, VibrationOnDetected = false, HorizontalOptions = LayoutOptions.Fill, VerticalOptions = LayoutOptions.Fill };
    private int _handled;

    public ScanPage(DeepLinkRouter router)
    {
        Title = "Scan";
        _camera.OnDetectionFinished += async (_, e) =>
        {
            var link = e.BarcodeResults.Select(r => r.RawValue).FirstOrDefault(DeepLinkRouter.IsWalletLink);
            if (link is null || Interlocked.Exchange(ref _handled, 1) == 1)
            {
                return;
            }

            _camera.CameraEnabled = false;
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                await Navigation.PopAsync();
                await router.OpenAsync(link);
            });
        };
        Content = new Grid { Children = { _camera } };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (await Methods.AskForRequiredPermissionAsync())
        {
            _camera.CameraEnabled = true;
        }
        else
        {
            await DisplayAlertAsync("Camera", "Scanning needs the camera. Allow it in the phone's settings.", "OK");
        }
    }

    protected override void OnDisappearing()
    {
        _camera.CameraEnabled = false;
        base.OnDisappearing();
    }
}
