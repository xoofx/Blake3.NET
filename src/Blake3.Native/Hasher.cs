// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Blake3;

/// <summary>
/// An incremental hash state that can accept any number of writes.
/// </summary>
/// <remarks>
/// Performance note: The <see cref="Update{T}"/> and <see cref="UpdateWithJoin{T}"/> methods perform poorly when the caller's input buffer is small.
/// See their method docs below. A 16 KiB buffer is large enough to leverage all currently supported SIMD instruction sets.
/// </remarks>
public unsafe partial struct Hasher : IDisposable
{
    private const string DllName = "blake3_dotnet";
    private void* _hasher;
    /// <summary>
    /// We are taking a limit of 1024 bytes to switch to a preemptive version,
    /// as it takes around 1μs on a x64 very recent CPU to complete, which is
    /// better aligned with the documentation of <see cref="SuppressGCTransitionAttribute"/>:
    /// `Native function always executes for a trivial amount of time (less than 1 microsecond).`
    /// </summary>
    private const int LimitPreemptive = 1024;

    /// <summary>
    /// Invalid constructor.
    /// </summary>
    [Obsolete("Use New() to create a new instance of Hasher", true)]
    public Hasher()
    {
    }

    private Hasher(void* hasher)
    {
        _hasher = hasher;
    }

    /// <summary>
    /// The default hash function.
    /// </summary>
    /// <param name="input">The input data to hash.</param>
    /// <returns>The calculated 256-bit/32-byte hash.</returns>
    /// <remarks>
    /// For an incremental version that accepts multiple writes <see cref="Update{T}"/>
    /// This function is always single-threaded. For multi-threading support <see cref="UpdateWithJoin"/> 
    /// </remarks>
    [SkipLocalsInit]
    public static Hash Hash(ReadOnlySpan<byte> input)
    {
        var hash = new Hash();
        HashCore(input, &hash);
        return hash;
    }

    /// <summary>
    /// The default hash function.
    /// </summary>
    /// <param name="input">The input data to hash.</param>
    /// <param name="output">The destination for the hash. An empty span requests no output.</param>
    /// <remarks>
    /// For an incremental version that accepts multiple writes <see cref="Update{T}"/>
    /// This function is always single-threaded. For multi-threading support <see cref="UpdateWithJoin"/> 
    /// </remarks>
    public static void Hash(ReadOnlySpan<byte> input, Span<byte> output)
    {
        if (output.IsEmpty) return;

        if (output.Length == Blake3.Hash.Size)
        {
            fixed (void* ptrOut = output)
            {
                HashCore(input, ptrOut);
            }
        }
        else
        {
            using var hasher = New();
            hasher.Update(input);
            hasher.Finalize(output);
        }
    }

    /// <summary>
    /// Gets the number of input bytes hashed since construction or the last <see cref="Reset"/>.
    /// </summary>
    /// <exception cref="NullReferenceException">The hasher is uninitialized or disposed.</exception>
    public readonly ulong BytesProcessed
    {
        get
        {
            if (_hasher == null) ThrowNullReferenceException();
            return blake3_count(_hasher);
        }
    }

    /// <summary>
    /// Copies the current hash state, including the mode, key and input processed so far.
    /// Unlike struct assignment, this creates a separate native handle.
    /// </summary>
    /// <returns>An independent hasher that must be disposed separately.</returns>
    /// <exception cref="NullReferenceException">The hasher is uninitialized or disposed.</exception>
    public readonly Hasher Clone()
    {
        if (_hasher == null) ThrowNullReferenceException();
        return new Hasher(blake3_clone(_hasher));
    }

    /// <summary>
    /// Dispose this instance.
    /// </summary>
    public void Dispose()
    {
        if (_hasher != null) blake3_delete(_hasher);
        _hasher = null;
    }

    /// <summary>
    /// Reset the Hasher to its initial state.
    /// </summary>
    /// <remarks>
    /// This is functionally the same as overwriting the Hasher with a new one, using the same key or context string if any.
    /// However, depending on how much inlining the optimizer does, moving a Hasher might copy its entire CV stack, most of which is useless uninitialized bytes.
    /// This methods avoids that copy.
    /// </remarks>
    public void Reset()
    {
        if (_hasher == null) ThrowNullReferenceException();
        blake3_reset(_hasher);
    }

    /// <summary>
    /// Add input bytes to the hash state. You can call this any number of times.
    /// </summary>
    /// <param name="data">The input data byte buffer to hash.</param>
    /// <remarks>
    /// This method is always single-threaded. For multi-threading support, see <see cref="UpdateWithJoin"/> below.
    ///
    /// Note that the degree of SIMD parallelism that update can use is limited by the size of this input buffer.
    /// The 8 KiB buffer currently used by std::io::copy is enough to leverage AVX2, for example, but not enough to leverage AVX-512.
    /// A 16 KiB buffer is large enough to leverage all currently supported SIMD instruction sets.
    /// </remarks>
    /// <exception cref="NullReferenceException">The hasher is uninitialized or disposed.</exception>
    public void Update(ReadOnlySpan<byte> data) => UpdateCore(data, join: false);

    /// <summary>
    /// Add input data to the hash state. You can call this any number of times.
    /// </summary>
    /// <typeparam name="T">Type of the data</typeparam>
    /// <param name="data">The data span to hash.</param>
    /// <remarks>
    /// This method is always single-threaded. For multi-threading support, see <see cref="UpdateWithJoin"/> below.
    ///
    /// Note that the degree of SIMD parallelism that update can use is limited by the size of this input buffer.
    /// The 8 KiB buffer currently used by std::io::copy is enough to leverage AVX2, for example, but not enough to leverage AVX-512.
    /// A 16 KiB buffer is large enough to leverage all currently supported SIMD instruction sets.
    /// </remarks>
    /// <exception cref="NullReferenceException">The hasher is uninitialized or disposed.</exception>
    public void Update<T>(ReadOnlySpan<T> data) where T : unmanaged => UpdateCore(data, join: false);

    /// <summary>
    /// Add input bytes to the hash state, as with update, but potentially using multi-threading.
    /// </summary>
    /// <param name="data">The input byte buffer.</param>
    /// <remarks>
    /// To get any performance benefit from multi-threading, the input buffer size needs to be very large.
    /// As a rule of thumb on x86_64, there is no benefit to multi-threading inputs less than 128 KiB.
    /// Other platforms have different thresholds, and in general you need to benchmark your specific use case.
    /// Where possible, memory mapping an entire input file is recommended, to take maximum advantage of multi-threading without needing to tune a specific buffer size.
    /// Where memory mapping is not possible, good multi-threading performance requires doing IO on a background thread, to avoid sleeping all your worker threads while the input buffer is (serially) refilled.
    /// This is quite complicated compared to memory mapping.
    /// </remarks>
    /// <exception cref="NullReferenceException">The hasher is uninitialized or disposed.</exception>
    public void UpdateWithJoin(ReadOnlySpan<byte> data) => UpdateCore(data, join: true);

    /// <summary>
    /// Add input data span to the hash state, as with update, but potentially using multi-threading.
    /// </summary>
    /// <param name="data">The input data buffer.</param>
    /// <remarks>
    /// To get any performance benefit from multi-threading, the input buffer size needs to be very large.
    /// As a rule of thumb on x86_64, there is no benefit to multi-threading inputs less than 128 KiB.
    /// Other platforms have different thresholds, and in general you need to benchmark your specific use case.
    /// Where possible, memory mapping an entire input file is recommended, to take maximum advantage of multi-threading without needing to tune a specific buffer size.
    /// Where memory mapping is not possible, good multi-threading performance requires doing IO on a background thread, to avoid sleeping all your worker threads while the input buffer is (serially) refilled.
    /// This is quite complicated compared to memory mapping.
    /// </remarks>
    /// <exception cref="NullReferenceException">The hasher is uninitialized or disposed.</exception>
    public void UpdateWithJoin<T>(ReadOnlySpan<T> data) where T : unmanaged => UpdateCore(data, join: true);

    /// <summary>
    /// Finalize the hash state and return the Hash of the input.
    /// </summary>
    /// <returns>The calculated 256-bit/32-byte hash.</returns>
    /// <exception cref="NullReferenceException">The hasher is uninitialized or disposed.</exception>
    /// <remarks>
    /// This method is idempotent. Calling it twice will give the same result. You can also add more input and finalize again.
    /// </remarks>
    [SkipLocalsInit]
#pragma warning disable 465
    public Hash Finalize()
#pragma warning restore 465
    {
        if (_hasher == null) ThrowNullReferenceException();
        var hash = new Hash();
        blake3_finalize(_hasher, &hash);
        return hash;
    }

    /// <summary>
    /// Finalize the hash state to the output span, which can supply any number of output bytes.
    /// </summary>
    /// <param name="hash">The destination for the hash, which may be empty.</param>
    /// <exception cref="NullReferenceException">The hasher is uninitialized or disposed.</exception>
    /// <remarks>
    /// This method is idempotent. Calling it twice will give the same result. You can also add more input and finalize again.
    /// </remarks>
    public void Finalize(Span<byte> hash)
    {
        if (_hasher == null) ThrowNullReferenceException();
        if (hash.IsEmpty) return;

        fixed (void* ptr = hash)
        {
            var size = hash.Length;
            if (size == Blake3.Hash.Size)
            {
                blake3_finalize(_hasher, ptr);
            }
            else
            {
                blake3_finalize_xof(_hasher, ptr, (void*)(IntPtr)hash.Length);
            }
        }
    }

    /// <summary>
    /// Finalize the hash state to the output span, which can supply any number of output bytes.
    /// </summary>
    /// <param name="offset">The offset to seek to in the output stream, relative to the start.</param>
    /// <param name="hash">The destination for the hash, which may be empty.</param>
    /// <exception cref="NullReferenceException">The hasher is uninitialized or disposed.</exception>
    /// <remarks>
    /// This method is idempotent. Calling it twice will give the same result. You can also add more input and finalize again.
    /// </remarks>
    public void Finalize(ulong offset, Span<byte> hash)
    {
        if (_hasher == null) ThrowNullReferenceException();
        if (hash.IsEmpty) return;

        fixed (void* ptr = hash)
        {
            blake3_finalize_seek_xof(_hasher, offset, ptr, (void*)(IntPtr)hash.Length);
        }
    }

    /// <summary>
    /// Finalize the hash state to the output span, which can supply any number of output bytes.
    /// </summary>
    /// <param name="offset">The offset to seek to in the output stream, relative to the start.</param>
    /// <param name="hash">The destination for the hash, which may be empty.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> is negative.</exception>
    /// <exception cref="NullReferenceException">The hasher is uninitialized or disposed.</exception>
    /// <remarks>
    /// This method is idempotent. Calling it twice will give the same result. You can also add more input and finalize again.
    /// </remarks>
    public void Finalize(long offset, Span<byte> hash)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(offset, 0);
        Finalize((ulong)offset, hash);
    }

    /// <summary>
    /// Construct a new Hasher for the regular hash function.
    /// </summary>
    /// <returns>A new instance of the hasher</returns>
    /// <remarks>
    /// The struct returned needs to be disposed explicitly.
    /// </remarks>
    public static Hasher New()
    {
        return new Hasher(blake3_new());
    }

    /// <summary>
    /// Construct a new Hasher for the keyed hash function.
    /// </summary>
    /// <param name="key">A 32 byte key.</param>
    /// <returns>A new instance of the hasher</returns>
    /// <remarks>
    /// The struct returned needs to be disposed explicitly.
    /// </remarks>
    public static Hasher NewKeyed(ReadOnlySpan<byte> key)
    {
        ValidateKey(key);

        fixed(void* ptr = key)
            return new Hasher(blake3_new_keyed(ptr));
    }

    /// <summary>
    /// Construct a new Hasher for the key derivation function.
    /// </summary>
    /// <returns>A new instance of the hasher</returns>
    /// <remarks>
    /// The struct returned needs to be disposed explicitly.
    /// </remarks>
    public static Hasher NewDeriveKey(string text)
    {
        return NewDeriveKey(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>
    /// Construct a new Hasher for the key derivation function.
    /// </summary>
    /// <param name="str">The UTF-8 context bytes, which may be empty.</param>
    /// <returns>A new instance of the hasher</returns>
    /// <remarks>
    /// The struct returned needs to be disposed explicitly.
    /// </remarks>
    public static Hasher NewDeriveKey(ReadOnlySpan<byte> str)
    {
        fixed (void* ptr = GetPinnableInput(str))
            return new Hasher(blake3_new_derive_key(ptr, (void*)str.Length));
    }

    private static Hash HashKeyedCore(ReadOnlySpan<byte> key, ReadOnlySpan<byte> input)
    {
        var hash = new Hash();
        fixed (byte* keyPtr = key)
        fixed (byte* inputPtr = GetPinnableInput(input))
        {
            blake3_keyed_hash(keyPtr, inputPtr, (nuint)input.Length, &hash);
        }
        return hash;
    }

    private static Hash DeriveKeyCore(ReadOnlySpan<byte> context, ReadOnlySpan<byte> keyMaterial)
    {
        var hash = new Hash();
        fixed (byte* contextPtr = GetPinnableInput(context))
        fixed (byte* materialPtr = GetPinnableInput(keyMaterial))
        {
            blake3_derive_key(contextPtr, (nuint)context.Length, materialPtr, (nuint)keyMaterial.Length, &hash);
        }
        return hash;
    }

    // Rust slices require a non-null address even for empty inputs. Pin a static byte
    // in that case, but always pass the original length to the native function.
    private static ReadOnlySpan<byte> GetPinnableInput(ReadOnlySpan<byte> input) =>
        input.IsEmpty ? "\0"u8 : input;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void HashCore(ReadOnlySpan<byte> input, void* output)
    {
        fixed (void* ptr = GetPinnableInput(input))
        {
            if (input.Length <= LimitPreemptive)
            {
                blake3_hash(ptr, (void*)input.Length, output);
            }
            else
            {
                blake3_hash_preemptive(ptr, (void*)input.Length, output);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void UpdateCore<T>(ReadOnlySpan<T> data, bool join) where T : unmanaged
    {
        if (_hasher == null) ThrowNullReferenceException();

        // Pinning an empty span can yield null, which Rust slices forbid even at length zero.
        if (data.IsEmpty) return;

        var size = (nuint)data.Length * (nuint)sizeof(T);
        fixed (void* ptr = data)
        {
            if (join)
            {
                blake3_update_rayon(_hasher, ptr, (void*)size);
            }
            else if (size <= LimitPreemptive)
            {
                blake3_update(_hasher, ptr, (void*)size);
            }
            else
            {
                blake3_update_preemptive(_hasher, ptr, (void*)size);
            }
        }
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowNullReferenceException()
    {
        throw new NullReferenceException("The Hasher is not initialized or already destroyed.");
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowArgumentNullException()
    {
        // ReSharper disable once NotResolvedInText
        throw new ArgumentNullException("data");
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowArgumentOutOfRange(int size)
    {
        // ReSharper disable once NotResolvedInText
        throw new ArgumentOutOfRangeException("output", $"Invalid size {size} of the output buffer. Expecting >= 32");
    }

    [LibraryImport(DllName)]
    [SuppressGCTransition]
    [UnmanagedCallConv(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    private static partial void* blake3_new();

    [LibraryImport(DllName)]
    [UnmanagedCallConv(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    private static partial void* blake3_clone(void* hasher);

    [LibraryImport(DllName)]
    [SuppressGCTransition]
    [UnmanagedCallConv(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    private static partial ulong blake3_count(void* hasher);

    [LibraryImport(DllName)]
    [SuppressGCTransition]
    [UnmanagedCallConv(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    private static partial void* blake3_new_keyed(void* ptr32Bytes);

    [LibraryImport(DllName)]
    [SuppressGCTransition]
    [UnmanagedCallConv(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    private static partial void* blake3_new_derive_key(void* ptr, void* size);
        
    [LibraryImport(DllName)]
    [SuppressGCTransition]
    [UnmanagedCallConv(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    private static partial void blake3_hash(void* ptr, void* size, void* ptrOut);

    [LibraryImport(DllName, EntryPoint = "blake3_hash")]
    [UnmanagedCallConv(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    private static partial void blake3_hash_preemptive(void* ptr, void* size, void* ptrOut);

    [LibraryImport(DllName)]
    [UnmanagedCallConv(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    private static partial void blake3_keyed_hash(byte* key, byte* input, nuint size, Hash* output);

    [LibraryImport(DllName)]
    [UnmanagedCallConv(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    private static partial void blake3_derive_key(byte* context, nuint contextSize, byte* material, nuint materialSize, Hash* output);

    [LibraryImport(DllName)]
    [SuppressGCTransition]
    [UnmanagedCallConv(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    private static partial void blake3_delete(void* hasher);

    [LibraryImport(DllName)]
    [SuppressGCTransition]
    [UnmanagedCallConv(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    private static partial void blake3_reset(void* hasher);

    [LibraryImport(DllName)]
    [SuppressGCTransition]
    [UnmanagedCallConv(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    private static partial void blake3_update(void* hasher, void* ptr, void* size);

    [LibraryImport(DllName, EntryPoint = "blake3_update")]
    [UnmanagedCallConv(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    private static partial void blake3_update_preemptive(void* hasher, void* ptr, void* size);

    [LibraryImport(DllName)]
    [UnmanagedCallConv(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    private static partial void blake3_update_rayon(void* hasher, void* ptr, void* size);

    [LibraryImport(DllName)]
    [SuppressGCTransition]
    [UnmanagedCallConv(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    private static partial void blake3_finalize(void* hasher, void* ptr);

    [LibraryImport(DllName)]
    [SuppressGCTransition]
    [UnmanagedCallConv(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    private static partial void blake3_finalize_xof(void* hasher, void* ptr, void* size);

    [LibraryImport(DllName)]
    [SuppressGCTransition]
    [UnmanagedCallConv(CallConvs = new Type[] { typeof(CallConvCdecl) })]
    private static partial void blake3_finalize_seek_xof(void* hasher, ulong offset, void* ptr, void* size);
}