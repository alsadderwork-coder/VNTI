using Com.Regula.Facesdk;
using Com.Regula.Facesdk.Callback;
using Com.Regula.Facesdk.Configuration;
using Com.Regula.Facesdk.Enums;
using Com.Regula.Facesdk.Exception;
using Com.Regula.Facesdk.Model.Results;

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
            throw new IdentityCaptureException(L.T("app.face.provider"));
        }

        await _one.WaitAsync(ct);
        try
        {
            var context = Platform.CurrentActivity ?? throw new InvalidOperationException("no foreground activity");
            var sdk = FaceSDK.Instance() ?? throw new IdentityCaptureException(L.T("app.face.noStart"));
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
            if (response.Exception?.ErrorCode is { } code && (Is(code, LivenessErrorCode.ApiCallFailed) || Is(code, LivenessErrorCode.SessionStartFailed)))
            {
                throw new IdentityCaptureException(L.T(await AnswersAsync(session.ServiceUrl, ct) ? "app.face.serviceError" : "app.face.unreachable"));
            }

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

    /// <summary>The SDK reports one error for a service that is away and one that fails: any HTTP answer means it is there.</summary>
    private static async Task<bool> AnswersAsync(string serviceUrl, CancellationToken ct)
    {
        // Through the app's own handler: Android reports the end of the time as an error of its own, which once closed the app.
        using var client = new HttpClient(new BusyHandler(new HttpClientHandler())) { Timeout = TimeSpan.FromSeconds(5) };
        try
        {
            using var answer = await client.GetAsync(new Uri($"{serviceUrl.TrimEnd('/')}/api/ping"), HttpCompletionOption.ResponseHeadersRead, ct);
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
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
                Is(code, LivenessErrorCode.CameraNoPermission) ? L.T("app.camera.denied")
                : Is(code, LivenessErrorCode.CameraNotAvailable) ? L.T("app.face.noCamera")
                : Is(code, LivenessErrorCode.NoLicense) ? L.T("app.face.notReady")
                : Is(code, LivenessErrorCode.ProcessingTimeout) ? L.T("app.face.slow")
                : $"{L.T("app.face.unfinished")} ({code?.Name()})");
        }

        if (!Is(response.Liveness, LivenessStatus.Passed) || response.TransactionId is not { Length: > 0 } transaction)
        {
            throw new IdentityCaptureException(L.T("app.face.notLive"));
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
                _completion.TrySetException(new IdentityCaptureException($"{L.T("app.face.noStart")} ({error?.ErrorCode?.Name() ?? "unknown"})"));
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
                _completion.TrySetException(new IdentityCaptureException(L.T("app.face.unfinished")));
            }
            else
            {
                _completion.TrySetResult(response);
            }
        }
    }
}
