using Com.Regula.Facesdk;
using Com.Regula.Facesdk.Callback;
using Com.Regula.Facesdk.Configuration;
using Com.Regula.Facesdk.Enums;
using Com.Regula.Facesdk.Exception;
using Com.Regula.Facesdk.Model.Results;
using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Droid;

/// <summary>
/// ADR-075: live face capture with Regula Face SDK for Android. The SDK runs its own camera screen and sends the session
/// to the Face API of the traveller's home country, whose address and one-time tag the home service gave. The phone
/// decides nothing: its result here only says whether to go on, and the home service asks the Face API itself.
/// The Core Basic library needs no licence file in the app; the licence is on the country's server.
/// </summary>
public sealed class RegulaIdentityCapture : IIdentityCapture
{
    private readonly SemaphoreSlim _one = new(1, 1);

    public string? Unavailable => null;

    public async Task<string?> CaptureAsync(IdentityCaptureView session, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Provider != IdentityCaptureView.Regula)
        {
            throw new IdentityCaptureException("Your country uses an identity provider this version of the app does not know. Update the app.");
        }

        await _one.WaitAsync(ct);
        try
        {
            var context = Platform.CurrentActivity ?? throw new InvalidOperationException("no foreground activity");
            var sdk = FaceSDK.Instance() ?? throw new IdentityCaptureException("The face check could not start on this phone.");
            await InitializeAsync(sdk, context, ct);
            sdk.ServiceUrl = session.ServiceUrl;

            using var builder = new LivenessConfiguration.Builder();
            builder.SetTag(session.Tag);
            // Active liveness: the traveller turns the head. The video is not uploaded: the check does not need it.
            builder.SetType(LivenessType.Active);
            builder.SetRecordingProcess(RecordingProcess.NotUpload);
            var listener = new LivenessListener();
            sdk.StartLiveness(context, (LivenessConfiguration)builder.Build()!, listener);
            using var response = await listener.Task.WaitAsync(ct);
            return Token(response, session.Tag);
        }
        finally
        {
            _one.Release();
        }
    }

    private static async Task InitializeAsync(FaceSDK sdk, global::Android.Content.Context context, CancellationToken ct)
    {
        if (sdk.IsInitialized)
        {
            return;
        }

        var listener = new InitListener();
        sdk.Initialize(context, listener);
        await listener.Task.WaitAsync(ct);
    }

    private static string? Token(LivenessResponse response, string tag)
    {
        if (response.Exception is { } error)
        {
            var code = error.ErrorCode;
            if (Is(code, LivenessErrorCode.Cancelled))
            {
                return null;
            }

            throw new IdentityCaptureException(
                Is(code, LivenessErrorCode.CameraNoPermission) ? "Allow VNTI to use the camera in the phone's settings, then try again."
                : Is(code, LivenessErrorCode.CameraNotAvailable) ? "The front camera is not available on this phone."
                : Is(code, LivenessErrorCode.ApiCallFailed) || Is(code, LivenessErrorCode.SessionStartFailed) ? "Your country's face check service could not be reached. Check the connection and try again."
                : Is(code, LivenessErrorCode.NoLicense) ? "Your country's face check service is not licensed or not ready. Try again later."
                : Is(code, LivenessErrorCode.ProcessingTimeout) ? "The face check took too long. Try again in good light."
                : $"The face check did not finish ({code?.Name()}). Try again in good light, with one face in the frame.");
        }

        if (!Is(response.Liveness, LivenessStatus.Passed) || response.TransactionId is not { Length: > 0 } transaction)
        {
            throw new IdentityCaptureException("The face check did not confirm a live person. Try again in good light, without glasses or a mask.");
        }

        return $"rgl1.{transaction}.{tag}";
    }

    // Java enum constants reach .NET as wrappers: compare by Java equality.
    private static bool Is(Java.Lang.Object? value, Java.Lang.Object? constant) => value is not null && constant is not null && value.Equals(constant);

    private sealed class InitListener : Java.Lang.Object, IFaceInitializationCompletion
    {
        private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Task => _completion.Task;

        public void OnInitCompleted(bool success, InitException? error)
        {
            if (success)
            {
                _completion.TrySetResult();
            }
            else
            {
                _completion.TrySetException(new IdentityCaptureException($"The face check could not start on this phone ({error?.ErrorCode?.Name() ?? "unknown"})."));
            }
        }
    }

    private sealed class LivenessListener : Java.Lang.Object, ILivenessCallback
    {
        private readonly TaskCompletionSource<LivenessResponse> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<LivenessResponse> Task => _completion.Task;

        // The name is the SDK's.
        public void OnLivenessCompete(LivenessResponse? response)
        {
            if (response is null)
            {
                _completion.TrySetException(new IdentityCaptureException("The face check returned nothing. Try again."));
            }
            else
            {
                _completion.TrySetResult(response);
            }
        }
    }
}
