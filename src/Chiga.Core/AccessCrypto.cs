using System.Globalization;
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

    /// <summary>Stored-hash prefix for a browser-stretched credential.</summary>
    public const string PrehashScheme = "prehash-sha256";

    /// <summary>Length of the client-derived secret: 32 bytes as lowercase hex.</summary>
    public const int PrehashHexLength = 64;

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

    /// <summary>
    /// Stores a client-stretched credential — 64 lowercase hex characters the
    /// browser derived with WebCrypto PBKDF2 — behind one salted SHA-256. Rows
    /// in this format never run a KDF in the Worker: the phone spends the CPU,
    /// the server compares. Format: <c>prehash-sha256$salt$hash</c>.
    /// </summary>
    public static string HashPrehash(string prehash)
    {
        ArgumentNullException.ThrowIfNull(prehash);
        if (!IsPrehashShaped(prehash))
        {
            throw new ArgumentException("A prehash is 64 lowercase hex characters.", nameof(prehash));
        }

        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        return $"{PrehashScheme}${Hex(salt)}${Hex(PrehashDigest(salt, prehash))}";
    }

    /// <summary>True when a stored hash is a client-stretched prehash row.</summary>
    public static bool IsPrehash(string? encoded)
        => encoded is not null
            && encoded.StartsWith(PrehashScheme + "$", StringComparison.Ordinal);

    /// <summary>
    /// A client-stretched secret is exactly 64 lowercase hex characters. Any
    /// other value (a plain password sent in the prehash field, or a truncated
    /// derivation) is refused rather than stored or compared.
    /// </summary>
    public static bool IsPrehashShaped(string? prehash)
    {
        if (prehash is null || prehash.Length != PrehashHexLength)
        {
            return false;
        }

        foreach (var c in prehash)
        {
            if (!(c is >= '0' and <= '9' or >= 'a' and <= 'f'))
            {
                return false;
            }
        }

        return true;
    }

    public static bool VerifyPrehash(string prehash, string encoded)
    {
        if (prehash is null || string.IsNullOrEmpty(encoded))
        {
            return false;
        }

        var parts = encoded.Split('$');
        if (parts.Length != 3 || parts[0] != PrehashScheme)
        {
            return false;
        }

        byte[] salt;
        byte[] expected;
        try
        {
            salt = Convert.FromHexString(parts[1]);
            expected = Convert.FromHexString(parts[2]);
        }
        catch (FormatException)
        {
            return false;
        }

        if (salt.Length == 0 || expected.Length == 0)
        {
            return false;
        }

        var actual = PrehashDigest(salt, prehash);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    public static string NewToken()
        => Hex(RandomNumberGenerator.GetBytes(TokenBytes));

    /// <summary>
    /// A short numeric code for an email verification or password reset
    /// (CHIGA-D-132). Uniform over 0..10^digits-1 by rejection sampling, so
    /// the modulo cannot bias the leading digits.
    /// </summary>
    public static string NewNumericCode(int digits = 6)
    {
        if (digits < 1 || digits > 9)
        {
            throw new ArgumentOutOfRangeException(nameof(digits));
        }

        uint limit = 1;
        for (var index = 0; index < digits; index++)
        {
            limit *= 10;
        }

        var ceiling = uint.MaxValue - (uint.MaxValue % limit);
        while (true)
        {
            var value = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(4), 0);
            if (value < ceiling)
            {
                return (value % limit).ToString(
                    "D" + digits.ToString(CultureInfo.InvariantCulture),
                    CultureInfo.InvariantCulture);
            }
        }
    }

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

    private static byte[] PrehashDigest(byte[] salt, string prehash)
    {
        var bytes = Encoding.UTF8.GetBytes(prehash);
        var buffer = new byte[salt.Length + bytes.Length];
        Buffer.BlockCopy(salt, 0, buffer, 0, salt.Length);
        Buffer.BlockCopy(bytes, 0, buffer, salt.Length, bytes.Length);
        return SHA256.HashData(buffer);
    }

    private static string Hex(byte[] bytes)
        => Convert.ToHexString(bytes).ToLowerInvariant();
}
