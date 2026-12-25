using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Vnti.Core.Domain.Enums;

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

    /// <summary>Staff passwords: length over composition rules, 15 characters because sign-in is single-factor while MFA is deferred (NIST SP 800-63B-4).</summary>
    public const int StaffMinimumLength = 15;

    /// <summary>
    /// ADR-079: travellers may use 8 characters with an upper case letter, a lower case letter, a number and a symbol.
    /// Temporary, decided by the product owner: the last step before deployment sets 15 again and drops the four kinds.
    /// </summary>
    public const int TravellerMinimumLength = 8;
    public const int MaximumLength = 128;

    /// <summary>What is wrong with a new password for this kind of account, or null.</summary>
    public static string? CheckPolicy(string? password, AccountKind kind)
    {
        var minimum = kind == AccountKind.Traveller ? TravellerMinimumLength : StaffMinimumLength;
        return password is null || password.Length < minimum ? $"password must be at least {minimum.ToString(CultureInfo.InvariantCulture)} characters"
            : password.Length > MaximumLength ? "password must be at most 128 characters"
            : kind == AccountKind.Traveller && !HasFourKinds(password) ? "password must have an upper case letter, a lower case letter, a number and a symbol"
            : null;
    }

    private static bool HasFourKinds(string password) =>
        password.Any(char.IsUpper) && password.Any(char.IsLower) && password.Any(char.IsDigit) && password.Any(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c));
}
