using System.Buffers.Text;
using System.Security.Cryptography;

namespace CopyFerry.Core.Security;

public static class Secrets
{
    public static byte[] Random32() => RandomNumberGenerator.GetBytes(32);

    /// <summary>URL-safe base64 without padding, used for tokens and secrets on the wire.</summary>
    public static string ToBase64Url(byte[] bytes) => Base64Url.EncodeToString(bytes);

    public static byte[]? FromBase64Url(string? s)
    {
        if (string.IsNullOrEmpty(s)) return null;
        try { return Base64Url.DecodeFromChars(s); }
        catch (FormatException) { return null; }
    }

    public static string Hash(byte[] secret) => Convert.ToHexStringLower(SHA256.HashData(secret));

    public static bool HashMatches(string storedHex, byte[] secret) =>
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(storedHex), SHA256.HashData(secret));
}
