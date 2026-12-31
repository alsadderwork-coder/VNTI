using Android.Nfc;
using Android.Nfc.Tech;
using Android.OS;
using Vnti.Mrtd;

namespace Vnti.Wallet.App.Droid;

/// <summary>
/// NFC reader mode on the current activity: the first ISO-DEP tag is the passport. Reading runs on the NFC
/// callback thread, which may block; the activity's reader mode is turned off when done or cancelled. The mode is one per
/// activity: a new read ends the one before it, and an ended read never turns off the mode of a newer one.
/// </summary>
public sealed class NfcPassportChipReader : IPassportChipReader
{
    private const int TimeoutMilliseconds = 10_000;

    /// <summary>How often the contact may be lost in one read before the holder is asked to start again.</summary>
    private const int MostLosses = 5;
    private TaskCompletionSource<ChipReadOutcome>? _current;

    public string? Unavailable
    {
        get
        {
            var adapter = NfcAdapter.GetDefaultAdapter(Platform.AppContext);
            return adapter is null ? L.T("app.chip.noNfc")
                : !adapter.IsEnabled ? L.T("app.chip.nfcOff")
                : null;
        }
    }

    public Action? TurnOn => NfcAdapter.GetDefaultAdapter(Platform.AppContext) is { IsEnabled: false }
        ? static () => Platform.CurrentActivity?.StartActivity(new global::Android.Content.Intent(global::Android.Provider.Settings.ActionNfcSettings))
        : null;

    public AntennaSpot Antenna =>
        OperatingSystem.IsAndroidVersionAtLeast(34) && NfcAdapter.GetDefaultAdapter(Platform.AppContext)?.NfcAntennaInfo is { } info ? Spot(info) : AntennaSpot.Usual;

    public async Task<ChipReadOutcome> ReadAsync(MrzKey key, IProgress<ChipReadProgress?> progress, Func<ChipReadResult, CancellationToken, Task<ChipChallengeView?>>? challenge, CancellationToken ct)
    {
        var activity = Platform.CurrentActivity ?? throw new InvalidOperationException("no foreground activity");
        var adapter = NfcAdapter.GetDefaultAdapter(activity) ?? throw new ChipException(L.T("app.chip.noNfc"));
        var completion = new TaskCompletionSource<ChipReadOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _current, completion)?.TrySetCanceled(CancellationToken.None);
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
            if (Interlocked.CompareExchange(ref _current, null, completion) == completion)
            {
                adapter.DisableReaderMode(activity);
            }
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android34.0")]
    private static AntennaSpot Spot(NfcAntennaInfo info)
    {
        List<(int X, int Y)> antennas = [];
        foreach (var antenna in info.AvailableNfcAntennas ?? [])
        {
            antennas.Add((antenna.LocationX, antenna.LocationY));
        }

        return AntennaSpot.Of(info.DeviceWidth, info.DeviceHeight, antennas);
    }

    private sealed class Callback(MrzKey key, IProgress<ChipReadProgress?> progress, Func<ChipReadResult, CancellationToken, Task<ChipChallengeView?>>? challenge, TaskCompletionSource<ChipReadOutcome> completion, CancellationToken ct)
        : Java.Lang.Object, NfcAdapter.IReaderCallback
    {
        private int _busy;
        private int _losses;

        public void OnTagDiscovered(Tag? tag)
        {
            if (tag is null || Interlocked.Exchange(ref _busy, 1) == 1)
            {
                return;
            }

            using var isoDep = IsoDep.Get(tag);
            if (isoDep is null)
            {
                completion.TrySetException(new ChipException("the tag is not ISO-DEP") { Refusal = ChipRefusal.NotPassport });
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
            catch (Java.IO.IOException)
            {
                // Also a TagLostException: the chip answered and then did not. Reader mode stays on, so the passport can come back.
                if (++_losses < MostLosses)
                {
                    progress.Report(null);
                }
                else
                {
                    completion.TrySetException(new ChipException($"the contact was lost {MostLosses} times"));
                }
            }
            catch (Exception e) when (e is ChipException or System.OperationCanceledException or HttpRequestException or HomeException)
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
