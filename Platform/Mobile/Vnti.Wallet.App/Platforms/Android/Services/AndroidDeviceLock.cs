using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Android.Content;
using Android.Hardware.Biometrics;
using Android.OS;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using CipherMode = Javax.Crypto.CipherMode;

namespace Vnti.Wallet.App.Droid;

/// <summary>
/// The unlock with Android's own question (ADR-096). The private key lives in the Android Keystore and works once after each
/// strong biometric or the phone's screen lock; the public key seals. Android ties a key to the enrolled biometrics only when
/// nothing else opens it, so a second key that only biometrics could open shows whether a fingerprint or face was added:
/// the system destroys it then. Android 11 and later; older versions cannot take the screen lock and a key together.
/// </summary>
internal sealed class AndroidDeviceLock : IDeviceLock
{
    private const string Provider = "AndroidKeyStore";
    private const string Key = "vnti.unlock";
    private const string Enrolment = "vnti.unlock.enrolment";
    private const string NoBiometrics = "unlock_without_biometrics";
    private const string Transformation = "RSA/ECB/OAEPWithSHA-1AndMGF1Padding";

    // BiometricManager.Authenticators.BIOMETRIC_STRONG and DEVICE_CREDENTIAL; the binding has them only from Android 11 on.
    private const int Strong = 0x000F;
    private const int Any = Strong | 0x8000;

    public bool CanUse => OperatingSystem.IsAndroidVersionAtLeast(30) && Can(Any);

    public TimeSpan Uptime => TimeSpan.FromMilliseconds(SystemClock.ElapsedRealtime());

    public void CreateKey()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            throw new PlatformNotSupportedException();
        }

        DeleteKey();
        var pair = KeyPairGenerator.GetInstance(KeyProperties.KeyAlgorithmRsa, Provider)!;
        pair.Initialize(new KeyGenParameterSpec.Builder(Key, KeyStorePurpose.Decrypt)
            .SetKeySize(2048)
            .SetDigests(KeyProperties.DigestSha1)
            .SetEncryptionPaddings(KeyProperties.EncryptionPaddingRsaOaep)
            .SetUserAuthenticationRequired(true)
            .SetUserAuthenticationParameters(0, (int)(KeyPropertiesAuthType.BiometricStrong | KeyPropertiesAuthType.DeviceCredential))
            .Build());
        pair.GenerateKeyPair();

        var biometrics = Can(Strong);
        Preferences.Default.Set(NoBiometrics, !biometrics);
        if (biometrics)
        {
            var witness = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, Provider)!;
            witness.Init(new KeyGenParameterSpec.Builder(Enrolment, KeyStorePurpose.Encrypt)
                .SetBlockModes(KeyProperties.BlockModeGcm)
                .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)
                .SetUserAuthenticationRequired(true)
                .SetUserAuthenticationParameters(0, (int)KeyPropertiesAuthType.BiometricStrong)
                .SetInvalidatedByBiometricEnrollment(true)
                .Build());
            witness.GenerateKey();
        }
    }

    public void DeleteKey()
    {
        var store = AndroidKeystoreHolderKeyStore.Store();
        foreach (var alias in new[] { Key, Enrolment })
        {
            if (store.ContainsAlias(alias))
            {
                store.DeleteEntry(alias);
            }
        }
    }

    public string Seal(string secret)
    {
        var certificate = AndroidKeystoreHolderKeyStore.Store().GetCertificate(Key) ?? throw new CryptographicException("the unlock key is missing");
        using var rsa = RSA.Create();
        rsa.ImportSubjectPublicKeyInfo(certificate.PublicKey!.GetEncoded()!, out _);
        return Convert.ToBase64String(rsa.Encrypt(Encoding.UTF8.GetBytes(secret), RSAEncryptionPadding.OaepSHA1));
    }

    public async Task<LockAnswer> OpenAsync(string sealedSecret, string title, string reason)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30) || Platform.CurrentActivity is not { } activity)
        {
            return new(LockResult.Refused);
        }

        Cipher cipher;
        try
        {
            var store = AndroidKeystoreHolderKeyStore.Store();
            if (EnrolmentChanged(store) || store.GetKey(Key, null) is not { } key)
            {
                return new(LockResult.Changed);
            }

            cipher = Cipher.GetInstance(Transformation)!;
            cipher.Init(CipherMode.DecryptMode, key);
        }
        catch (Exception e) when (e is KeyPermanentlyInvalidatedException or UnrecoverableKeyException)
        {
            // The screen lock was removed or reset.
            return new(LockResult.Changed);
        }

        var answer = new Answer();
        using var prompt = new BiometricPrompt.Builder(activity)
            .SetTitle(title)
            .SetSubtitle(reason)
            .SetAllowedAuthenticators(Any)
            .Build();
        using var cancel = new CancellationSignal();
        prompt.Authenticate(new BiometricPrompt.CryptoObject(cipher), cancel, activity.MainExecutor!, answer);
        var (opened, problem) = await answer.Task;
        if (opened is null)
        {
            return new(LockResult.Refused, Problem: problem);
        }

        try
        {
            return new(LockResult.Opened, Encoding.UTF8.GetString(opened.DoFinal(Convert.FromBase64String(sealedSecret))!));
        }
        catch (GeneralSecurityException)
        {
            return new(LockResult.Changed);
        }
    }

    [SupportedOSPlatform("android30.0")]
    private static bool EnrolmentChanged(KeyStore store)
    {
        if (Preferences.Default.Get(NoBiometrics, false))
        {
            // There was no biometric when the unlock was turned on; the first one added counts as a change too.
            return Can(Strong);
        }

        if (store.GetKey(Enrolment, null) is not { } witness)
        {
            return true;
        }

        // Only starting is allowed without a confirmation, and it fails when the key was destroyed.
        Cipher.GetInstance("AES/GCM/NoPadding")!.Init(CipherMode.EncryptMode, witness);
        return false;
    }

    [SupportedOSPlatform("android30.0")]
    private static bool Can(int authenticators) =>
        ((BiometricManager?)Platform.AppContext.GetSystemService(Context.BiometricService))?.CanAuthenticate(authenticators) == BiometricCode.Success;

    [SupportedOSPlatform("android30.0")]
    private sealed class Answer : BiometricPrompt.AuthenticationCallback
    {
        private readonly TaskCompletionSource<(Cipher? Opened, string? Problem)> _answer = new();

        public Task<(Cipher? Opened, string? Problem)> Task => _answer.Task;

        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? result) => _answer.TrySetResult((result?.CryptoObject?.Cipher, null));

        public override void OnAuthenticationError(BiometricErrorCode errorCode, Java.Lang.ICharSequence? errString) =>
            // Closing the question is a choice, not a problem to report.
            _answer.TrySetResult((null, errorCode is BiometricErrorCode.UserCanceled or BiometricErrorCode.Canceled ? null : errString?.ToString()));
    }
}
