// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

#nullable enable

using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Blake3;

/// <summary>
/// An output of the default size, 32 bytes, which provides constant-time equality checking.
/// </summary>
/// <remarks>
/// This hash is returned by <see cref="Hasher.Hash(System.ReadOnlySpan{byte})"/>.
/// This hash struct provides structural equality.
/// Hash text consists of exactly 64 hexadecimal digits. Parsing accepts either case;
/// formatting always uses lowercase. Format strings and format providers are ignored.
/// </remarks>
public struct Hash : IEquatable<Hash>, ISpanParsable<Hash>, ISpanFormattable
{
    /// <summary>
    /// The size of this hash is 32 bytes.
    /// </summary>
    public const int Size = 32;

    private const int HexLength = Size * 2;

    // Use explicit fields to avoid garbage at debugging time
#pragma warning disable 169
    private byte _byte1;
    private byte _byte2;
    private byte _byte3;
    private byte _byte4;
    private byte _byte5;
    private byte _byte6;
    private byte _byte7;
    private byte _byte8;
    private byte _byte9;
    private byte _byte10;
    private byte _byte11;
    private byte _byte12;
    private byte _byte13;
    private byte _byte14;
    private byte _byte15;
    private byte _byte16;
    private byte _byte17;
    private byte _byte18;
    private byte _byte19;
    private byte _byte20;
    private byte _byte21;
    private byte _byte22;
    private byte _byte23;
    private byte _byte24;
    private byte _byte25;
    private byte _byte26;
    private byte _byte27;
    private byte _byte28;
    private byte _byte29;
    private byte _byte30;
    private byte _byte31;
    private byte _byte32;
#pragma warning restore 169

    /// <summary>
    /// Copies bytes to this hash. The input data must be 32 bytes.
    /// </summary>
    /// <param name="data">A 32-byte buffer.</param>
    public void CopyFromBytes(ReadOnlySpan<byte> data)
    {
        if (data.Length != 32) ThrowArgumentOutOfRange(data.Length);
        data.CopyTo(this.AsSpan());
    }

    /// <summary>
    /// Creates a hash from an input data that must be 32 bytes.
    /// </summary>
    /// <param name="data">A 32-byte buffer.</param>
    /// <returns>The 32-byte hash.</returns>
    [SkipLocalsInit]
    public static Hash FromBytes(ReadOnlySpan<byte> data)
    {
        if (data.Length != 32) ThrowArgumentOutOfRange(data.Length);
        var hash = new Hash();
        hash.CopyFromBytes(data);
        return hash;
    }

    /// <summary>Parses a hash from exactly 64 hexadecimal digits, in either case.</summary>
    /// <param name="s">The hexadecimal string.</param>
    /// <returns>The parsed hash.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is null.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not exactly 64 hexadecimal digits.</exception>
    public static Hash Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Parses a hash from exactly 64 hexadecimal digits, in either case.</summary>
    /// <param name="s">The hexadecimal characters.</param>
    /// <returns>The parsed hash.</returns>
    /// <exception cref="FormatException"><paramref name="s"/> is not exactly 64 hexadecimal digits.</exception>
    public static Hash Parse(ReadOnlySpan<char> s) =>
        TryParse(s, out var result) ? result : throw new FormatException("Expected exactly 64 hexadecimal digits.");

    /// <summary>Tries to parse a hash from exactly 64 hexadecimal digits, in either case.</summary>
    /// <param name="s">The hexadecimal string.</param>
    /// <param name="result">The parsed hash on success, or the default hash on failure.</param>
    /// <returns><see langword="true"/> if parsing succeeded; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, out Hash result) => TryParse(s.AsSpan(), out result);

    /// <summary>Tries to parse a hash from exactly 64 hexadecimal digits, in either case.</summary>
    /// <param name="s">The hexadecimal characters.</param>
    /// <param name="result">The parsed hash on success, or the default hash on failure.</param>
    /// <returns><see langword="true"/> if parsing succeeded; otherwise, <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out Hash result)
    {
        result = default;
        if (s.Length != HexLength) return false;

        var bytes = result.AsSpan();
        for (var i = 0; i < bytes.Length; i++)
        {
            var high = HexValue(s[i * 2]);
            var low = HexValue(s[i * 2 + 1]);
            if (high < 0 || low < 0)
            {
                result = default;
                return false;
            }
            bytes[i] = (byte)((high << 4) | low);
        }
        return true;
    }

    static Hash IParsable<Hash>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static Hash ISpanParsable<Hash>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<Hash>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Hash result) =>
        TryParse(s, out result);

    static bool ISpanParsable<Hash>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Hash result) =>
        TryParse(s, out result);

    public bool Equals(Hash other)
    {
        return CryptographicOperations.FixedTimeEquals(AsSpan(), other.AsSpan());
    }

    public override bool Equals(object? obj)
    {
        return obj is Hash other && Equals(other);
    }

    public override int GetHashCode()
    {
        var values = MemoryMarshal.Cast<byte, int>(this.AsSpan());
        int hashcode = 0;
        for (int i = 0; i < values.Length; i++)
        {
            hashcode = (hashcode * 397) ^ values[i];
        }
        return hashcode;
    }

    /// <summary>Returns the hash as 64 lowercase hexadecimal digits.</summary>
    public override string ToString() =>
#if NET9_0_OR_GREATER
        Convert.ToHexStringLower(AsSpan());
#else
        string.Create(HexLength, this, static (span, hash) => hash.TryFormat(span, out _));
#endif

    /// <summary>Writes the hash as 64 lowercase hexadecimal digits without allocating a string.</summary>
    /// <param name="destination">The buffer to receive the characters.</param>
    /// <param name="charsWritten">64 on success, or zero if the buffer is too short.</param>
    /// <returns><see langword="false"/> if the buffer is too short, leaving it unchanged; otherwise, <see langword="true"/>.</returns>
    public bool TryFormat(Span<char> destination, out int charsWritten)
    {
        if (destination.Length < HexLength)
        {
            charsWritten = 0;
            return false;
        }

#if NET9_0_OR_GREATER
        // .NET 9.0.0 checks the destination length backwards (dotnet/runtime#110228).
        return Convert.TryToHexStringLower(AsSpan(), destination[..HexLength], out charsWritten);
#else
        const string Hex = "0123456789abcdef";
        var bytes = AsSpan();
        for (var i = 0; i < bytes.Length; i++)
        {
            var b = bytes[i];
            destination[i * 2] = Hex[b >> 4];
            destination[i * 2 + 1] = Hex[b & 0xF];
        }
        charsWritten = HexLength;
        return true;
#endif
    }

    string IFormattable.ToString(string? format, IFormatProvider? formatProvider) => ToString();

    bool ISpanFormattable.TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider) =>
        TryFormat(destination, out charsWritten);

    /// <summary>
    /// Creates a span from a hash. The span returned has to follow the same lifetime than the hash referenced.
    /// </summary>
    /// <returns>The hash of the span</returns>
    [UnscopedRef]
    public Span<byte> AsSpan()
    {
        return MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref this, 1));
    }

    public static bool operator ==(Hash left, Hash right)
    {
        return left.Equals(right);
    }

    public static bool operator !=(Hash left, Hash right)
    {
        return !left.Equals(right);
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowArgumentOutOfRange(int size)
    {
        throw new ArgumentOutOfRangeException("data", $"Invalid size {size} of the data. Expecting 32");
    }

    private static int HexValue(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'a' and <= 'f' => c - 'a' + 10,
        >= 'A' and <= 'F' => c - 'A' + 10,
        _ => -1,
    };
}