using System.Text.Json;

namespace Vnti.Wallet.App.Services;

public enum LockResult
{
    /// <summary>The phone confirmed the person.</summary>
    Opened,

    /// <summary>The person closed the question, or did not pass it; the sign-in stays sealed.</summary>
    Refused,

    /// <summary>A fingerprint, face or the screen lock of the phone changed: only the password helps now.</summary>
    Changed,
}

public sealed record LockAnswer(LockResult Result, string? Secret = null, string? Problem = null);

/// <summary>
/// A secret that only the person this phone knows can read (ADR-096): sealed with a key of the phone's secure hardware that
/// works once after each fingerprint, face or screen lock. Sealing needs no confirmation, so a renewed sign-in stays sealed.
/// </summary>
public interface IDeviceLock
{
    /// <summary>The phone has a screen lock and can ask for it this way.</summary>
    bool CanUse { get; }

    /// <summary>Time since the phone started, asleep or not; the traveller cannot change it like the clock.</summary>
    TimeSpan Uptime { get; }

    void CreateKey();

    void DeleteKey();

    string Seal(string secret);

    Task<LockAnswer> OpenAsync(string sealedSecret, string title, string reason);
}

/// <summary>Off Android (the library build): no lock.</summary>
public sealed class UnsupportedDeviceLock : IDeviceLock
{
    public bool CanUse => false;

    public TimeSpan Uptime => TimeSpan.FromMilliseconds(Environment.TickCount64);

    public void CreateKey() => throw new PlatformNotSupportedException();

    public void DeleteKey()
    {
    }

    public string Seal(string secret) => throw new PlatformNotSupportedException();

    public Task<LockAnswer> OpenAsync(string sealedSecret, string title, string reason) => throw new PlatformNotSupportedException();
}

/// <summary>
/// Keeps the renewal token of the sign-in (ADR-096). Without the unlock it is in SecureStorage. With it, storage holds only the
/// sealed token, and the open one is in memory from an unlock until the app locks again.
/// </summary>
public sealed class SessionVault(IDeviceLock device)
{
    private const string OpenKey = "vnti.refresh-token";
    private const string SealedKey = "vnti.sealed-token";
    private const string OwnerKey = "vnti.unlock-owner";
    private const string OfferedKey = "unlock_offered";
    private static readonly TimeSpan LockAfter = TimeSpan.FromMinutes(5);

    private string? _token;
    private TimeSpan? _left;

    /// <summary>The unlock is on and the app is locked: nothing is asked from the service until it opens.</summary>
    public bool IsLocked { get; private set; }

    /// <summary>The first name of whom the unlock is for; null while it is off.</summary>
    public string? Owner { get; private set; }

    public bool IsOn => Owner is not null;

    public bool CanUse => device.CanUse;

    /// <summary>Offered once on this phone, and again after an unlock that was on ended.</summary>
    public bool OfferDue
    {
        get => !IsOn && CanUse && !Preferences.Default.Get(OfferedKey, false);
        set => Preferences.Default.Set(OfferedKey, !value);
    }

    /// <summary>At the start of the app: locked when the unlock is on.</summary>
    public async Task<bool> LockAtStartAsync()
    {
        _left = null;
        Owner = (await OwnerAsync())?.Name;
        Lock();
        return IsLocked;
    }

    public void Left() => _left = device.Uptime;

    /// <summary>Back in front of the person: locked when they were away long enough.</summary>
    public bool Returned()
    {
        var left = _left;
        _left = null;
        if (left is { } since && device.Uptime - since >= LockAfter)
        {
            Lock();
        }

        return IsLocked;
    }

    public async Task<string?> ReadAsync()
    {
        if (IsLocked)
        {
            // Nobody to show an error to: the lock page is in front.
            throw new TaskCanceledException();
        }

        return _token ??= await SecureStorage.Default.GetAsync(OpenKey);
    }

    public async Task KeepAsync(string token)
    {
        _token = token;
        IsLocked = false;
        if (IsOn)
        {
            await SecureStorage.Default.SetAsync(SealedKey, device.Seal(token));
        }
        else
        {
            await SecureStorage.Default.SetAsync(OpenKey, token);
        }
    }

    /// <summary>Signing in with the password again keeps the unlock only for the same account.</summary>
    public async Task SignedInAsync(string email, string token)
    {
        if (IsOn && !string.Equals((await OwnerAsync())?.Email, email, StringComparison.OrdinalIgnoreCase))
        {
            Forget();
        }

        await KeepAsync(token);
    }

    /// <summary>Asks the phone who is there, and opens the sign-in for them.</summary>
    public async Task<LockAnswer> OpenAsync()
    {
        if (await SecureStorage.Default.GetAsync(SealedKey) is not { } kept)
        {
            Forget();
            return new(LockResult.Changed);
        }

        var answer = await device.OpenAsync(kept, L.T("app.unlock.title"), L.T("app.unlock.how"));
        if (answer.Result == LockResult.Opened)
        {
            _token = answer.Secret;
            IsLocked = false;
        }
        else if (answer.Result == LockResult.Changed)
        {
            Forget();
        }

        return answer;
    }

    /// <summary>Turns the unlock on, once the phone has confirmed the person; else everything stays as it was.</summary>
    public async Task<bool> TurnOnAsync(TravellerSessionView session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (await ReadAsync() is not { } token)
        {
            return false;
        }

        device.CreateKey();
        var kept = device.Seal(token);
        if ((await device.OpenAsync(kept, L.T("app.unlock.turnOn"), L.T("app.unlock.how"))).Result != LockResult.Opened)
        {
            device.DeleteKey();
            return false;
        }

        var name = session.DisplayName?.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? session.Email;
        await SecureStorage.Default.SetAsync(OwnerKey, JsonSerializer.Serialize(new OwnerOf(session.Email, name)));
        Owner = name;
        // The token may have been renewed while the phone asked.
        await KeepAsync(_token ?? token);
        SecureStorage.Default.Remove(OpenKey);
        return true;
    }

    public async Task TurnOffAsync()
    {
        if (await ReadAsync() is { } token)
        {
            await SecureStorage.Default.SetAsync(OpenKey, token);
        }

        Drop();
    }

    /// <summary>The sign-in ended: nothing of it stays on this phone.</summary>
    public void Forget()
    {
        if (IsOn)
        {
            OfferDue = true;
        }

        _token = null;
        SecureStorage.Default.Remove(OpenKey);
        Drop();
    }

    private void Drop()
    {
        IsLocked = false;
        Owner = null;
        SecureStorage.Default.Remove(SealedKey);
        SecureStorage.Default.Remove(OwnerKey);
        device.DeleteKey();
    }

    private void Lock()
    {
        IsLocked = IsOn;
        if (IsLocked)
        {
            _token = null;
        }
    }

    private static async Task<OwnerOf?> OwnerAsync() => await SecureStorage.Default.GetAsync(OwnerKey) is { } json ? JsonSerializer.Deserialize<OwnerOf>(json) : null;

    private sealed record OwnerOf(string Email, string Name);
}
