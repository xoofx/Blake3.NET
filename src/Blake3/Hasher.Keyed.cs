using System;
using System.Text;

namespace Blake3;

#if BLAKE3_NATIVE
public partial struct Hasher
#else
public sealed partial class Hasher
#endif
{
    /// <summary>The required key length in bytes for keyed hashing.</summary>
    public const int KeySize = 32;

    /// <summary>Computes a 32-byte keyed BLAKE3 hash of the input.</summary>
    /// <param name="key">The 32-byte secret key.</param>
    /// <param name="input">The bytes to authenticate.</param>
    /// <returns>The authentication tag.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="key"/> is not exactly 32 bytes.</exception>
    public static Hash HashKeyed(ReadOnlySpan<byte> key, ReadOnlySpan<byte> input)
    {
        ValidateKey(key);
        return HashKeyedCore(key, input);
    }

    /// <summary>Derives a 32-byte subkey from key material and an application-specific context.</summary>
    /// <param name="context">A globally unique, fixed context string identifying the use of this key.</param>
    /// <param name="keyMaterial">The input key material. This is not a password hashing function.</param>
    /// <returns>The derived key.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
    public static Hash DeriveKey(string context, ReadOnlySpan<byte> keyMaterial)
    {
        ArgumentNullException.ThrowIfNull(context);
        var length = Encoding.UTF8.GetByteCount(context);
        Span<byte> utf8 = length <= 256 ? stackalloc byte[length] : new byte[length];
        Encoding.UTF8.GetBytes(context, utf8);
        return DeriveKeyCore(utf8, keyMaterial);
    }

    /// <summary>Derives a 32-byte subkey using a UTF-8 context, replacing invalid UTF-8 sequences.</summary>
    /// <param name="context">The UTF-8 bytes of a globally unique, fixed context string.</param>
    /// <param name="keyMaterial">The input key material. This is not a password hashing function.</param>
    /// <returns>The derived key.</returns>
    public static Hash DeriveKey(ReadOnlySpan<byte> context, ReadOnlySpan<byte> keyMaterial) =>
        DeriveKeyCore(context, keyMaterial);

    private static void ValidateKey(ReadOnlySpan<byte> key)
    {
        if (key.Length != KeySize)
        {
            throw new ArgumentOutOfRangeException(nameof(key), "Expecting the key to be 32 bytes");
        }
    }
}
