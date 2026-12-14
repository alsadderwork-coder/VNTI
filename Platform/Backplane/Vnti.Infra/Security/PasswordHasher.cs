using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Vnti.Infra.Security;

/// <summary>
/// PBKDF2-HMAC-SHA256 password hashing (ADR-020). Format: pbkdf2-sha256$iterations$salt$hash.
/// The iteration count is configuration; stored hashes keep their own count, so it can be raised.
/// </summary>
public sealed class PasswordHasher(int iterations)
{
    public const int DefaultIterations = 600_000;
    private const string Scheme = "pbkdf2-sha256";
    private const int SaltSize = 16;
    private const int HashSize = 32;

    public string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA256, HashSize);
        return string.Join('$', Scheme, iterations.ToString(CultureInfo.InvariantCulture), Convert.ToBase64String(salt), Convert.ToBase64String(hash));
    }

    public static bool Verify(string password, string stored)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(stored);
        var parts = stored.Split('$');
        if (parts.Length != 4 || parts[0] != Scheme || !int.TryParse(parts[1], CultureInfo.InvariantCulture, out var storedIterations))
        {
            return false;
        }

        var salt = Convert.FromBase64String(parts[2]);
        var expected = Convert.FromBase64String(parts[3]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, storedIterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    /// <summary>Password policy for new passwords: length over composition rules. 15 characters because sign-in is single-factor while MFA is deferred (NIST SP 800-63B-4).</summary>
    public static string? CheckPolicy(string? password) =>
        password is null || password.Length < 15 ? "password must be at least 15 characters"
        : password.Length > 128 ? "password must be at most 128 characters"
        : null;
}
