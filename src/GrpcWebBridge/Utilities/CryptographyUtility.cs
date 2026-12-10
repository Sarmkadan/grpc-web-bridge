#nullable enable
// =============================================================================
// Author: Vladyslav Zaiets | https://sarmkadan.com
// CTO & Software Architect
// =============================================================================

using System.Security.Cryptography;
using System.Text;

namespace GrpcWebBridge.Utilities;

/// <summary>
/// Cryptographic utilities for hashing, encryption, and token generation.
/// Provides secure methods for password hashing, data encryption, and random token creation.
/// </summary>
public static class CryptographyUtility
{
    private const int HashIterations = 100000;
    private const int LegacyHashIterations = 10000;
    private const int SaltSize = 16; // 128 bits
    private const int KeySize = 32; // 256 bits

    /// <summary>
    /// Generates a secure hash of the input string using PBKDF2-SHA256.
    /// The encoded value includes the iteration count, salt, and hash, separated by periods.
    /// </summary>
    public static string HashPassword(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            HashIterations,
            HashAlgorithmName.SHA256,
            KeySize);

        return $"{HashIterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    /// <summary>
    /// Verifies a password against a PBKDF2-SHA256 hash using a fixed-time comparison.
    /// Supports both the current iteration-prefixed format and the legacy Base64 format,
    /// which uses 10,000 iterations.
    /// </summary>
    public static bool VerifyPassword(string password, string hash)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        ArgumentException.ThrowIfNullOrEmpty(hash);

        try
        {
            byte[] salt;
            byte[] storedHash;
            int iterations;
            var components = hash.Split('.');

            if (components.Length == 3)
            {
                if (!int.TryParse(components[0], out iterations) || iterations <= 0)
                {
                    return false;
                }

                salt = Convert.FromBase64String(components[1]);
                storedHash = Convert.FromBase64String(components[2]);
            }
            else if (components.Length == 1)
            {
                var hashBytes = Convert.FromBase64String(hash);
                if (hashBytes.Length != SaltSize + KeySize)
                {
                    return false;
                }

                iterations = LegacyHashIterations;
                salt = hashBytes[..SaltSize];
                storedHash = hashBytes[SaltSize..];
            }
            else
            {
                return false;
            }

            if (salt.Length != SaltSize || storedHash.Length != KeySize)
            {
                return false;
            }

            var computedHash = Rfc2898DeriveBytes.Pbkdf2(
                password,
                salt,
                iterations,
                HashAlgorithmName.SHA256,
                KeySize);

            return CryptographicOperations.FixedTimeEquals(computedHash, storedHash);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Generates a random token suitable for authentication or CSRF protection.
    /// </summary>
    public static string GenerateToken(int length = 32)
    {
        if (length < 16)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "Token length must be at least 16 bytes");
        }

        using (var rng = RandomNumberGenerator.Create())
        {
            var tokenBytes = new byte[length];
            rng.GetBytes(tokenBytes);
            return Convert.ToBase64String(tokenBytes);
        }
    }

    /// <summary>
    /// Generates a random API key with alphanumeric characters.
    /// More suitable for human-readable tokens.
    /// </summary>
    public static string GenerateApiKey(int length = 32)
    {
        if (length < 16)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "API key length must be at least 16 characters");
        }

        const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

        // GetString samples uniformly from the alphabet (no modulo bias).
        return RandomNumberGenerator.GetString(chars, length);
    }

    /// <summary>
    /// Computes SHA256 hash of a string.
    /// Useful for checksums and data integrity verification.
    /// </summary>
    public static string ComputeSha256(string input)
    {
        ArgumentException.ThrowIfNullOrEmpty(input);

        using (var sha256 = SHA256.Create())
        {
            var hashedBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(input));
            return Convert.ToHexString(hashedBytes);
        }
    }

    /// <summary>
    /// Computes HMAC-SHA256 of a string with a secret key.
    /// Useful for message authentication and integrity verification.
    /// </summary>
    public static string ComputeHmacSha256(string input, string secretKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(input);
        ArgumentException.ThrowIfNullOrEmpty(secretKey);

        using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secretKey)))
        {
            var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(input));
            return Convert.ToHexString(hash);
        }
    }

    /// <summary>
    /// Encrypts a string using AES-256-GCM.
    /// The 256-bit key is SHA-256 of the full UTF-8 key, so every character contributes.
    /// Returns Base64-encoded ciphertext with IV and authentication tag.
    /// </summary>
    public static string EncryptAes256(string plaintext, string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(plaintext);
        ArgumentException.ThrowIfNullOrEmpty(key);

        if (key.Length < 32)
        {
            throw new ArgumentException("Key must be at least 32 characters", nameof(key));
        }

        try
        {
            var keyBytes = DeriveAesKey(key);
            var plaintextBytes = Encoding.UTF8.GetBytes(plaintext);
            var iv = new byte[12]; // 96-bit IV for GCM
            var tag = new byte[16]; // 128-bit auth tag

            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(iv);
            }

            using (var cipher = new AesGcm(keyBytes))
            {
                var ciphertext = new byte[plaintextBytes.Length];
                cipher.Encrypt(iv, plaintextBytes, ciphertext, tag);

                // Combine IV + ciphertext + tag
                var result = new byte[iv.Length + ciphertext.Length + tag.Length];
                Array.Copy(iv, 0, result, 0, iv.Length);
                Array.Copy(ciphertext, 0, result, iv.Length, ciphertext.Length);
                Array.Copy(tag, 0, result, iv.Length + ciphertext.Length, tag.Length);

                return Convert.ToBase64String(result);
            }
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("Encryption failed", ex);
        }
    }

    /// <summary>
    /// Decrypts an AES-256-GCM encrypted string.
    /// Tries the current key derivation first. For ASCII keys it falls back to the legacy
    /// derivation (first 32 characters) so ciphertext written by older versions still decrypts.
    /// </summary>
    public static string DecryptAes256(string ciphertext, string key)
    {
        if (string.IsNullOrEmpty(ciphertext))
        {
            throw new ArgumentException("Ciphertext cannot be null or empty", nameof(ciphertext));
        }

        if (string.IsNullOrEmpty(key) || key.Length < 32)
        {
            throw new ArgumentException("Key must be at least 32 characters", nameof(key));
        }

        try
        {
            var result = Convert.FromBase64String(ciphertext);

            const int ivLength = 12;
            const int tagLength = 16;
            var decryptedLength = result.Length - ivLength - tagLength;

            if (decryptedLength <= 0)
            {
                throw new InvalidOperationException("Invalid ciphertext format");
            }

            var iv = new byte[ivLength];
            var encryptedData = new byte[decryptedLength];
            var tag = new byte[tagLength];

            Array.Copy(result, 0, iv, 0, ivLength);
            Array.Copy(result, ivLength, encryptedData, 0, decryptedLength);
            Array.Copy(result, ivLength + decryptedLength, tag, 0, tagLength);

            try
            {
                return DecryptAesGcm(iv, encryptedData, tag, DeriveAesKey(key));
            }
            catch (CryptographicException) when (Ascii.IsValid(key))
            {
                // Legacy ciphertext: key bytes were the first 32 ASCII characters.
                return DecryptAesGcm(iv, encryptedData, tag, DeriveLegacyAesKey(key));
            }
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("Decryption failed", ex);
        }
    }

    /// <summary>
    /// Derives a 256-bit AES key as SHA-256 of the full UTF-8 encoded key.
    /// </summary>
    private static byte[] DeriveAesKey(string key)
    {
        return SHA256.HashData(Encoding.UTF8.GetBytes(key));
    }

    /// <summary>
    /// Legacy key derivation: the first 32 characters as UTF-8. Yields 32 bytes only for ASCII keys.
    /// </summary>
    private static byte[] DeriveLegacyAesKey(string key)
    {
        return Encoding.UTF8.GetBytes(key[..32]);
    }

    private static string DecryptAesGcm(byte[] iv, byte[] encryptedData, byte[] tag, byte[] keyBytes)
    {
        using (var cipher = new AesGcm(keyBytes))
        {
            var plaintext = new byte[encryptedData.Length];
            cipher.Decrypt(iv, encryptedData, tag, plaintext);
            return Encoding.UTF8.GetString(plaintext);
        }
    }

}
