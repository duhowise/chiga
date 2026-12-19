using System.Security.Cryptography;
using System.Text;

namespace Chiga.Core;

/// <summary>
/// Password and session-secret primitives. Passwords are stored as PBKDF2-SHA256
/// with a random per-user salt; session cookies carry a random token whose
/// SHA-256 hash is stored, and CSRF secrets use a fixed-time comparison.
/// </summary>
public static class AccessCrypto
{
    public const int SaltBytes = 16;
    public const int HashBytes = 32;
    public const int Iterations = 100_000;
    public const int WorkerIterations = 10_000;
    public const int TokenBytes = 32;

    public static string HashPassword(string password, int iterations = Iterations)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (iterations <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(iterations));
        }

        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            iterations,
            HashAlgorithmName.SHA256,
            HashBytes);
        return $"pbkdf2-sha256${iterations}${Hex(salt)}${Hex(hash)}";
    }

    public static bool VerifyPassword(string password, string encoded)
    {
        if (password is null || string.IsNullOrEmpty(encoded))
        {
            return false;
        }

        var parts = encoded.Split('$');
        if (parts.Length != 4 || parts[0] != "pbkdf2-sha256")
        {
            return false;
        }

        if (!int.TryParse(parts[1], out var iterations) || iterations <= 0)
        {
            return false;
        }

        byte[] salt;
        byte[] expected;
        try
        {
            salt = Convert.FromHexString(parts[2]);
            expected = Convert.FromHexString(parts[3]);
        }
        catch (FormatException)
        {
            return false;
        }

        if (salt.Length == 0 || expected.Length == 0)
        {
            return false;
        }

        var actual = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            iterations,
            HashAlgorithmName.SHA256,
            expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    public static string NewToken()
        => Hex(RandomNumberGenerator.GetBytes(TokenBytes));

    public static string HashToken(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return Hex(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    public static bool FixedTimeEquals(string? left, string? right)
    {
        if (left is null || right is null)
        {
            return false;
        }

        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);
        return CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }

    private static string Hex(byte[] bytes)
        => Convert.ToHexString(bytes).ToLowerInvariant();
}
