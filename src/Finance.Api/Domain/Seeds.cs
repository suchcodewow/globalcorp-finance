using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Globalcorp.Finance.Domain;

/// <summary>
/// Per-customer seeds, identical to every other Globalcorp service:
/// the most significant 64 bits of a type-3 (MD5) UUID of <c>"&lt;domain&gt;:&lt;username&gt;"</c>
/// (Java's <c>UUID.nameUUIDFromBytes(...).getMostSignificantBits()</c>).
/// </summary>
public static class Seeds
{
    public const string Domain = "finance";

    public static long ForUser(string username, string domain = Domain)
    {
        // MD5 is used only to derive a stable demo seed, never for security.
#pragma warning disable CA5351
        byte[] hash = MD5.HashData(Encoding.UTF8.GetBytes(domain + ":" + username));
#pragma warning restore CA5351
        hash[6] = (byte)((hash[6] & 0x0f) | 0x30); // version 3
        hash[8] = (byte)((hash[8] & 0x3f) | 0x80); // IETF variant
        return BinaryPrimitives.ReadInt64BigEndian(hash.AsSpan(0, 8));
    }

    /// <summary>Folds the 64-bit seed into the 32-bit seed System.Random accepts.</summary>
    public static int ToRandomSeed(long seed) => unchecked((int)(seed ^ (seed >>> 32)));
}
