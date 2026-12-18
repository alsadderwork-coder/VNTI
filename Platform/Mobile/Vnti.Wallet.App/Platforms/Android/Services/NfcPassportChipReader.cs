using Android.Nfc;
using Android.Nfc.Tech;
using Android.OS;
using Vnti.Mrtd;
using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Droid;

/// <summary>
/// NFC reader mode on the current activity: the first ISO-DEP tag is the passport. Reading runs on the NFC
/// callback thread, which may block; the activity's reader mode is turned off when done or cancelled.
/// </summary>
public sealed class NfcPassportChipReader : IPassportChipReader
{
    private const int TimeoutMilliseconds = 10_000;

    public string? Unavailable
    {
        get
        {
            var adapter = NfcAdapter.GetDefaultAdapter(Platform.AppContext);
            return adapter is null ? "This phone has no NFC reader."
                : !adapter.IsEnabled ? "NFC is turned off. Turn it on in the phone's settings and try again."
                : null;
        }
    }

    public async Task<ChipReadOutcome> ReadAsync(MrzKey key, IProgress<ChipReadProgress> progress, Func<ChipReadResult, CancellationToken, Task<ChipChallengeView?>>? challenge, CancellationToken ct)
    {
        var activity = Platform.CurrentActivity ?? throw new InvalidOperationException("no foreground activity");
        var adapter = NfcAdapter.GetDefaultAdapter(activity) ?? throw new ChipException("This phone has no NFC reader.");
        var completion = new TaskCompletionSource<ChipReadOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        var callback = new Callback(key, progress, challenge, completion, ct);
        var extras = new Bundle();
        extras.PutInt(NfcAdapter.ExtraReaderPresenceCheckDelay, 1000);
        adapter.EnableReaderMode(activity, callback, NfcReaderFlags.NfcA | NfcReaderFlags.NfcB | NfcReaderFlags.SkipNdefCheck | NfcReaderFlags.NoPlatformSounds, extras);
        await using var _ = ct.Register(() => completion.TrySetCanceled(ct));
        try
        {
            return await completion.Task;
        }
        finally
        {
            adapter.DisableReaderMode(activity);
        }
    }

    private sealed class Callback(MrzKey key, IProgress<ChipReadProgress> progress, Func<ChipReadResult, CancellationToken, Task<ChipChallengeView?>>? challenge, TaskCompletionSource<ChipReadOutcome> completion, CancellationToken ct)
        : Java.Lang.Object, NfcAdapter.IReaderCallback
    {
        private int _busy;

        public void OnTagDiscovered(Tag? tag)
        {
            if (tag is null || Interlocked.Exchange(ref _busy, 1) == 1)
            {
                return;
            }

            using var isoDep = IsoDep.Get(tag);
            if (isoDep is null)
            {
                completion.TrySetException(new ChipException("This is not a passport chip."));
                return;
            }

            try
            {
                isoDep.Connect();
                isoDep.Timeout = TimeoutMilliseconds;
                var reader = new PassportReader(new IsoDepTransport(isoDep));
                // The home service's challenge is fetched while the passport stays on the phone (ADR-063).
                completion.TrySetResult(ChipReadOutcome.RunAsync(reader, key, progress, challenge, ct).GetAwaiter().GetResult());
            }
            catch (TagLostException)
            {
                completion.TrySetException(new ChipException("The passport moved away from the phone. Hold it still and try again."));
            }
            catch (Exception e) when (e is ChipException or Java.IO.IOException or System.OperationCanceledException or HttpRequestException or HomeException)
            {
                completion.TrySetException(e);
            }
            finally
            {
                try
                {
                    isoDep.Close();
                }
                catch (Java.IO.IOException)
                {
                }

                Interlocked.Exchange(ref _busy, 0);
            }
        }
    }

    private sealed class IsoDepTransport(IsoDep isoDep) : IChipTransport
    {
        public Task<byte[]> TransceiveAsync(byte[] command, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(isoDep.Transceive(command) ?? throw new ChipException("the chip did not answer"));
        }
    }
}
