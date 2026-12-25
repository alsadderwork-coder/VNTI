using IOnFailureListener = Android.Gms.Tasks.IOnFailureListener;
using IOnSuccessListener = Android.Gms.Tasks.IOnSuccessListener;
using Vnti.Mrtd;
using Vnti.Wallet.App.Services;
using Xamarin.Google.MLKit.Vision.Common;
using Xamarin.Google.MLKit.Vision.Text;
using Xamarin.Google.MLKit.Vision.Text.Latin;

namespace Vnti.Wallet.App.Droid;

/// <summary>
/// MRZ from a picture of the data page with Google ML Kit text recognition (bundled Latin model, on the device). The
/// traveller checks the fields it fills.
/// </summary>
public sealed class MlKitMrzScanner : IMrzScanner
{
    public bool IsAvailable => true;

    public async Task<ScannedMrz?> ReadAsync(byte[] picture, CancellationToken ct)
    {
        // The picture was already turned upright when it was chosen (PickedFiles).
        using var bitmap = await global::Android.Graphics.BitmapFactory.DecodeByteArrayAsync(picture, 0, picture.Length);
        if (bitmap is null)
        {
            return null;
        }

        using var recognizer = TextRecognition.GetClient(TextRecognizerOptions.DefaultOptions);
        var listener = new Listener();
        recognizer.Process(InputImage.FromBitmap(bitmap, 0)).AddOnSuccessListener(listener).AddOnFailureListener(listener);
        try
        {
            var text = await listener.Task.WaitAsync(ct);
            return MrzText.FindScanned(text.TextBlocks.SelectMany(b => b.Lines).Select(l => l.Text ?? string.Empty), DateOnly.FromDateTime(DateTime.UtcNow));
        }
        catch (Java.Lang.Exception)
        {
            // Not readable: the traveller types the details.
            return null;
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
