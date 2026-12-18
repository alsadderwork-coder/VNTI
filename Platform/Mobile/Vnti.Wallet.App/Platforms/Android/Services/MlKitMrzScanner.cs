using IOnFailureListener = Android.Gms.Tasks.IOnFailureListener;
using IOnSuccessListener = Android.Gms.Tasks.IOnSuccessListener;
using Vnti.Mrtd;
using Vnti.Wallet.App.Services;
using Xamarin.Google.MLKit.Vision.Common;
using Xamarin.Google.MLKit.Vision.Text;
using Xamarin.Google.MLKit.Vision.Text.Latin;

namespace Vnti.Wallet.App.Droid;

/// <summary>
/// MRZ from a photo of the data page with Google ML Kit text recognition (bundled Latin model, on device: the
/// photo is not uploaded). A camera photo is deleted after recognition; a gallery picture stays where it was
/// (the app does not delete it). The traveller checks the fields before use.
/// </summary>
public sealed class MlKitMrzScanner : IMrzScanner
{
    public bool IsAvailable => true;

    public async Task<ScannedMrz?> ScanAsync(bool fromGallery, CancellationToken ct)
    {
        var photo = fromGallery
            ? (await MediaPicker.Default.PickPhotosAsync(new MediaPickerOptions { Title = "Picture of the passport data page" })).FirstOrDefault()
            : await MediaPicker.Default.CapturePhotoAsync(new MediaPickerOptions { Title = "Photo of the passport data page" });
        if (photo is null)
        {
            return null;
        }

        try
        {
            var image = InputImage.FromFilePath(Platform.AppContext, global::Android.Net.Uri.FromFile(new Java.IO.File(photo.FullPath))!);
            using var recognizer = TextRecognition.GetClient(TextRecognizerOptions.DefaultOptions);
            var listener = new Listener();
            recognizer.Process(image).AddOnSuccessListener(listener).AddOnFailureListener(listener);
            var text = await listener.Task.WaitAsync(ct);
            var lines = text.TextBlocks.SelectMany(b => b.Lines).Select(l => l.Text ?? string.Empty);
            return MrzText.FindScanned(lines, DateOnly.FromDateTime(DateTime.UtcNow));
        }
        finally
        {
            // Only the camera photo is the app's own; a gallery picture is left where the traveller keeps it.
            if (!fromGallery)
            {
                File.Delete(photo.FullPath);
            }
        }
    }

    private sealed class Listener : Java.Lang.Object, IOnSuccessListener, IOnFailureListener
    {
        private readonly TaskCompletionSource<Text> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<Text> Task => _completion.Task;

        public void OnSuccess(Java.Lang.Object? result)
        {
            if (result is Text text)
            {
                _completion.TrySetResult(text);
            }
            else
            {
                _completion.TrySetException(new InvalidOperationException("text recognition returned nothing"));
            }
        }

        public void OnFailure(Java.Lang.Exception e) => _completion.TrySetException(e);
    }
}
