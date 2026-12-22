using System.Buffers.Binary;
using System.Security.Cryptography;

namespace CopyFerry.Core.Pairing;

/// <summary>The 6 digits both screens show in manual pairing (SPEC section 7, docs/PROTOCOL.md).</summary>
public static class PairingCode
{
    /// <summary>What the PC sends before it sees the phone's nonce: hex SHA-256 of its own nonce.</summary>
    public static string Commitment(byte[] pcNonce) => Convert.ToHexStringLower(SHA256.HashData(pcNonce));

    /// <summary>First 4 bytes of SHA256(fp || pcNonce || phoneNonce), big-endian, mod 1 000 000.</summary>
    public static string Compute(byte[] certFingerprint, byte[] pcNonce, byte[] phoneNonce)
    {
        var hash = SHA256.HashData([.. certFingerprint, .. pcNonce, .. phoneNonce]);
        return (BinaryPrimitives.ReadUInt32BigEndian(hash) % 1_000_000).ToString("D6");
    }

    /// <summary>"482913" shown as "482 913".</summary>
    public static string Display(string code) => code.Length == 6 ? $"{code[..3]} {code[3..]}" : code;
}
