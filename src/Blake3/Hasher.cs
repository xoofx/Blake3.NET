// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Blake3;

/// <summary>
/// A fully managed incremental BLAKE3 hash state that can accept any number of writes.
/// </summary>
/// <remarks>
/// Instances are not thread-safe. Use <see cref="New"/>, <see cref="NewKeyed"/>, or
/// <see cref="NewDeriveKey(string)"/> to construct an instance.
/// Dispose instances promptly to clear their state and return internal buffers to the shared pool.
/// </remarks>
public sealed partial class Hasher : IDisposable
{
    private const int ChainingValueLength = 8;
    private const int ParallelThresholdBytes = 192 * 1024;
    private const int MinimumParallelBytesPerWorker = 64 * 1024;

    // The key and current chaining value occupy eight words each, followed by the block.
    private const int BlockOffset = 2 * ChainingValueLength;
    private const int BlockWords = Blake3ManagedCore.BlockLength / sizeof(uint);
    private const int StateWords = BlockOffset + BlockWords;
    private const int StackWords = Blake3ManagedCore.MaximumDepth * ChainingValueLength;
    private uint[] _state = ArrayPool<uint>.Shared.Rent(StateWords);
    private uint[] _chainingValueStack = Array.Empty<uint>();
    private readonly uint _flags;

    private ulong _chunkCounter;
    private int _blockLength;
    private int _blocksCompressed;
    private int _stackLength;
    private bool _disposed;

    /// <summary>
    /// Invalid constructor.
    /// </summary>
    [Obsolete("Use New() to create a new instance of Hasher", true)]
    public Hasher()
    {
        _state.AsSpan().Clear();
    }

    private Hasher(ReadOnlySpan<uint> keyWords, uint flags)
    {
        keyWords.CopyTo(KeyWords);
        keyWords.CopyTo(ChunkChainingValue);
        Block.Clear();
        _flags = flags;
    }

    private Hasher(Hasher source)
    {
        source._state.AsSpan(0, StateWords).CopyTo(_state);
        _flags = source._flags;
        _chunkCounter = source._chunkCounter;
        _blockLength = source._blockLength;
        _blocksCompressed = source._blocksCompressed;
        _stackLength = source._stackLength;
        if (_stackLength != 0)
        {
            _chainingValueStack = ArrayPool<uint>.Shared.Rent(StackWords);
            source.ChainingValueStack[..(_stackLength * ChainingValueLength)].CopyTo(_chainingValueStack);
        }
    }

    /// <summary>
    /// Gets the number of input bytes hashed since construction or the last <see cref="Reset"/>.
    /// </summary>
    /// <exception cref="ObjectDisposedException">This instance has been disposed.</exception>
    public ulong BytesProcessed
    {
        get
        {
            ThrowIfDisposed();
            return _chunkCounter * Blake3ManagedCore.ChunkLength + (uint)ChunkStateLength;
        }
    }

    /// <summary>
    /// Copies the current hash state, including the mode, key and input processed so far.
    /// </summary>
    /// <returns>An independent hasher that must be disposed separately.</returns>
    /// <exception cref="ObjectDisposedException">This instance has been disposed.</exception>
    public Hasher Clone()
    {
        ThrowIfDisposed();
        return new Hasher(this);
    }

    /// <summary>
    /// Calculates the default 256-bit BLAKE3 hash.
    /// </summary>
    /// <param name="input">The bytes to hash.</param>
    /// <returns>The calculated 32-byte hash.</returns>
    [SkipLocalsInit]
    public static Hash Hash(ReadOnlySpan<byte> input)
    {
        Unsafe.SkipInit(out Hash hash);
        if (input.Length <= Blake3ManagedCore.ChunkLength)
        {
            if (BitConverter.IsLittleEndian)
            {
                if (System.Runtime.Intrinsics.X86.Sse41.IsSupported)
                {
                    Blake3ManagedCore.HashChunk32Sse41(
                        ref MemoryMarshal.GetReference(Blake3ManagedCore.InitializationVector),
                        ref MemoryMarshal.GetReference(input),
                        input.Length,
                        0,
                        0,
                        Blake3ManagedCore.ChunkEnd | Blake3ManagedCore.Root,
                        ref Unsafe.As<Hash, uint>(ref hash));
                    return hash;
                }

                if (System.Runtime.Intrinsics.Arm.AdvSimd.Arm64.IsSupported)
                {
                    Blake3ManagedCore.HashChunk32ScalarArm64(
                        ref MemoryMarshal.GetReference(Blake3ManagedCore.InitializationVector),
                        ref MemoryMarshal.GetReference(input),
                        input.Length,
                        0,
                        0,
                        Blake3ManagedCore.ChunkEnd | Blake3ManagedCore.Root,
                        ref Unsafe.As<Hash, uint>(ref hash));
                    return hash;
                }
            }

            Blake3ManagedCore.HashSingleChunk(input, hash.AsSpan(), Blake3ManagedCore.InitializationVector, 0);
        }
        else
        {
            Blake3ManagedCore.HashAllAtOnce(input, hash.AsSpan(), Blake3ManagedCore.InitializationVector, 0);
        }

        return hash;
    }

    /// <summary>
    /// Calculates a BLAKE3 extendable output of any length.
    /// </summary>
    /// <param name="input">The bytes to hash.</param>
    /// <param name="output">The destination for the hash output.</param>
    public static void Hash(ReadOnlySpan<byte> input, Span<byte> output) =>
        HashCore(input, output, Blake3ManagedCore.InitializationVector, 0);

    private static void HashCore(ReadOnlySpan<byte> input, Span<byte> output, ReadOnlySpan<uint> keyWords, uint mode)
    {
        if (input.Length <= Blake3ManagedCore.ChunkLength)
        {
            Blake3ManagedCore.HashSingleChunk(input, output, keyWords, mode);
            return;
        }

        Blake3ManagedCore.HashAllAtOnce(input, output, keyWords, mode);
    }

    private static Hash HashKeyedCore(ReadOnlySpan<byte> key, ReadOnlySpan<byte> input)
    {
        Span<uint> keyWords = stackalloc uint[ChainingValueLength];
        Blake3ManagedCore.BytesToWords(key, keyWords);
        return HashWithKey(input, keyWords, Blake3ManagedCore.KeyedHash);
    }

    private static Hash DeriveKeyCore(ReadOnlySpan<byte> context, ReadOnlySpan<byte> keyMaterial)
    {
        Span<uint> contextKey = stackalloc uint[ChainingValueLength];
        GetContextKey(context, contextKey);
        return HashWithKey(keyMaterial, contextKey, Blake3ManagedCore.DeriveKeyMaterial);
    }

    private static Hash HashWithKey(ReadOnlySpan<byte> input, Span<uint> keyWords, uint mode)
    {
        try
        {
            var hash = new Hash();
            HashCore(input, hash.AsSpan(), keyWords, mode);
            return hash;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(keyWords));
        }
    }

    /// <summary>
    /// Constructs a managed hasher for the regular hash function.
    /// </summary>
    /// <returns>A new managed hasher.</returns>
    public static Hasher New() => new(Blake3ManagedCore.InitializationVector, 0);

    /// <summary>
    /// Constructs a managed hasher for the keyed hash function.
    /// </summary>
    /// <param name="key">The 32-byte secret key.</param>
    /// <returns>A new managed keyed hasher.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="key"/> is not exactly 32 bytes.</exception>
    public static Hasher NewKeyed(ReadOnlySpan<byte> key)
    {
        ValidateKey(key);
        Span<uint> keyWords = stackalloc uint[ChainingValueLength];
        Blake3ManagedCore.BytesToWords(key, keyWords);
        return new Hasher(keyWords, Blake3ManagedCore.KeyedHash);
    }

    /// <summary>
    /// Constructs a managed hasher for the key derivation function.
    /// </summary>
    /// <param name="text">A globally unique, application-specific context string.</param>
    /// <returns>A new managed key derivation hasher.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public static Hasher NewDeriveKey(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return NewDeriveKey(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>
    /// Constructs a managed hasher for the key derivation function from a UTF-8 context.
    /// </summary>
    /// <param name="str">A UTF-8 encoded, globally unique, application-specific context string.</param>
    /// <returns>A new managed key derivation hasher.</returns>
    /// <remarks>Invalid UTF-8 is replaced to match the native wrapper's lossy UTF-8 conversion.</remarks>
    public static Hasher NewDeriveKey(ReadOnlySpan<byte> str)
    {
        Span<uint> contextKey = stackalloc uint[ChainingValueLength];
        GetContextKey(str, contextKey);
        var hasher = new Hasher(contextKey, Blake3ManagedCore.DeriveKeyMaterial);
        CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(contextKey));
        return hasher;
    }

    /// <summary>
    /// Resets this instance to its initial state while preserving its mode and key.
    /// </summary>
    /// <exception cref="ObjectDisposedException">This instance has been disposed.</exception>
    public void Reset()
    {
        ThrowIfDisposed();
        KeyWords.CopyTo(ChunkChainingValue);
        CryptographicOperations.ZeroMemory(Block);
        _chainingValueStack.AsSpan().Clear();
        _chunkCounter = 0;
        _blockLength = 0;
        _blocksCompressed = 0;
        _stackLength = 0;
    }

    /// <summary>
    /// Adds bytes to the hash state.
    /// </summary>
    /// <param name="data">The bytes to hash.</param>
    /// <exception cref="ObjectDisposedException">This instance has been disposed.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Update(ReadOnlySpan<byte> data)
    {
        ThrowIfDisposed();
        // A full block may be the final block. Compress it only when another byte arrives.
        var length = _blockLength;
        if (data.Length <= Blake3ManagedCore.BlockLength - length)
        {
            data.CopyTo(Block[length..]);
            _blockLength = length + data.Length;
            return;
        }

        UpdateAcrossBlocks(data);
    }

    private void UpdateAcrossBlocks(ReadOnlySpan<byte> data)
    {
        Span<uint> chunkChainingValue = stackalloc uint[8];

        while (!data.IsEmpty)
        {
            if (ChunkStateLength == Blake3ManagedCore.ChunkLength)
            {
                CompleteChunkState(chunkChainingValue);
            }

            if (ChunkStateLength == 0 && data.Length > Blake3ManagedCore.ChunkLength)
            {
                // Hash the largest aligned power-of-two subtree of complete chunks (keeping at
                // least one byte for the final chunk state) so streaming Update uses full wide
                // SIMD leaf and parent compression.
                var completeChunks = (data.Length - 1) / Blake3ManagedCore.ChunkLength;
                var largestPow2 = 1 << System.Numerics.BitOperations.Log2((uint)completeChunks);
                var subtreeChunks = _chunkCounter == 0
                    ? largestPow2
                    : Math.Min(
                        largestPow2,
                        (int)Math.Min(
                            1UL << 30,
                            1UL << Math.Min(30, System.Numerics.BitOperations.TrailingZeroCount(_chunkCounter))));
                var subtreeBytes = subtreeChunks * Blake3ManagedCore.ChunkLength;
                Blake3ManagedCore.CompressSubtreeToChainingValue(
                    data[..subtreeBytes],
                    KeyWords,
                    _chunkCounter,
                    _flags,
                    chunkChainingValue);
                _chunkCounter += (ulong)subtreeChunks;
                AddSubtreeChainingValue(
                    chunkChainingValue,
                    _chunkCounter,
                    System.Numerics.BitOperations.Log2((uint)subtreeChunks));
                ResetChunkState(_chunkCounter);
                data = data[subtreeBytes..];
                continue;
            }

            var take = Math.Min(Blake3ManagedCore.ChunkLength - ChunkStateLength, data.Length);
            UpdateChunkState(data[..take]);
            data = data[take..];
        }
    }

    /// <summary>
    /// Adds the in-memory bytes of unmanaged values to the hash state.
    /// </summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="data">The values whose in-memory representation is hashed.</param>
    /// <exception cref="ObjectDisposedException">This instance has been disposed.</exception>
    public void Update<T>(ReadOnlySpan<T> data) where T : unmanaged => Update(MemoryMarshal.AsBytes(data));

    /// <summary>
    /// Adds bytes to the hash state, with the same result as <see cref="Update(ReadOnlySpan{byte})"/>.
    /// </summary>
    /// <param name="data">The bytes to hash.</param>
    /// <remarks>Large aligned subtrees are hashed in parallel; smaller inputs use the serial update path.</remarks>
    /// <exception cref="ObjectDisposedException">This instance has been disposed.</exception>
    public void UpdateWithJoin(ReadOnlySpan<byte> data)
    {
        ThrowIfDisposed();
        if (data.Length < ParallelThresholdBytes || Environment.ProcessorCount <= 1)
        {
            Update(data);
            return;
        }

        Span<uint> chunkChainingValue = stackalloc uint[8];
        if (ChunkStateLength != 0)
        {
            var take = Math.Min(Blake3ManagedCore.ChunkLength - ChunkStateLength, data.Length);
            if (take != 0)
            {
                Update(data[..take]);
                data = data[take..];
            }

            if (data.IsEmpty)
            {
                return;
            }

            CompleteChunkState(chunkChainingValue);
        }

        // Keep at least one byte (and therefore the final chunk output) in the ordinary chunk
        // state. Finalization needs that output to apply the root flag exactly as serial Update does.
        var completeChunkCount = (data.Length - 1) / Blake3ManagedCore.ChunkLength;
        var chunkDegree = Blake3ManagedCore.SimdChunkDegree;
        var misalignedChunks = (int)(_chunkCounter & (ulong)(chunkDegree - 1));
        var alignmentChunks = misalignedChunks == 0 ? 0 : chunkDegree - misalignedChunks;
        if (completeChunkCount < alignmentChunks)
        {
            Update(data);
            return;
        }

        var minTaskChunks = Math.Min(chunkDegree, 4);
        var parallelChunkCount = ((completeChunkCount - alignmentChunks) / minTaskChunks) * minTaskChunks;
        var parallelByteLength = parallelChunkCount * Blake3ManagedCore.ChunkLength;
        if (parallelChunkCount < 2 * chunkDegree || parallelByteLength < ParallelThresholdBytes)
        {
            Update(data);
            return;
        }

        if (alignmentChunks != 0)
        {
            var alignmentByteLength = alignmentChunks * Blake3ManagedCore.ChunkLength;
            ProcessCompleteChunks(data[..alignmentByteLength], alignmentChunks, chunkChainingValue);
            data = data[alignmentByteLength..];
        }

        // Partition the aligned range into power-of-two subtrees (32 KiB for <2 MiB, 64 KiB for
        // 2-16 MiB, 128 KiB above) so workers run wide SIMD parent compression while dynamic
        // claiming avoids stragglers on heterogeneous cores.
        var maxSubtreeChunks = parallelChunkCount >= 16384 ? 128
            : parallelChunkCount >= 2048 ? 64
            : 32;
        if (maxSubtreeChunks < chunkDegree)
        {
            maxSubtreeChunks = chunkDegree;
        }

        var maxTasks = (parallelChunkCount / maxSubtreeChunks) + 64;
        var taskDescriptors = ArrayPool<ulong>.Shared.Rent(maxTasks);
        var taskCount = 0;
        var remainingChunks = parallelChunkCount;
        var posChunks = _chunkCounter;
        var byteOffset = 0;
        while (remainingChunks >= minTaskChunks)
        {
            var maxAligned = posChunks == 0
                ? maxSubtreeChunks
                : (int)Math.Min(
                    (ulong)maxSubtreeChunks,
                    1UL << Math.Min(30, System.Numerics.BitOperations.TrailingZeroCount(posChunks)));
            var largestPow2 = 1 << System.Numerics.BitOperations.Log2((uint)remainingChunks);
            var taskChunks = Math.Min(maxAligned, largestPow2);
            taskDescriptors[taskCount++] = ((ulong)(uint)byteOffset << 32) | (uint)taskChunks;
            byteOffset += taskChunks * Blake3ManagedCore.ChunkLength;
            posChunks += (ulong)taskChunks;
            remainingChunks -= taskChunks;
        }

        // Pad each worker's output slot to 128 bytes (32 uints) to avoid false sharing on both
        // 64-byte x64 cache lines and 128-byte Arm64 cache lines.
        const int OutputSlotStride = 32;
        var subtreeChainingValues = ArrayPool<uint>.Shared.Rent(taskCount * OutputSlotStride);
        try
        {
            HashSubtreesInParallel(
                data[..parallelByteLength],
                taskDescriptors,
                taskCount,
                subtreeChainingValues,
                OutputSlotStride);

            for (var task = 0; task < taskCount; task++)
            {
                var taskChunks = (int)(uint)taskDescriptors[task];
                _chunkCounter += (ulong)taskChunks;
                AddSubtreeChainingValue(
                    subtreeChainingValues.AsSpan(task * OutputSlotStride, ChainingValueLength),
                    _chunkCounter,
                    System.Numerics.BitOperations.Log2((uint)taskChunks));
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(
                MemoryMarshal.AsBytes(subtreeChainingValues.AsSpan(0, taskCount * OutputSlotStride)));
            ArrayPool<uint>.Shared.Return(subtreeChainingValues);
            ArrayPool<ulong>.Shared.Return(taskDescriptors);
        }

        ResetChunkState(_chunkCounter);
        Update(data[parallelByteLength..]);
    }

    /// <summary>
    /// Adds the in-memory bytes of unmanaged values to the hash state, with the same result as <see cref="Update{T}"/>.
    /// </summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="data">The values whose in-memory representation is hashed.</param>
    /// <remarks>Large aligned subtrees are hashed in parallel; smaller inputs use the serial update path.</remarks>
    /// <exception cref="ObjectDisposedException">This instance has been disposed.</exception>
    public void UpdateWithJoin<T>(ReadOnlySpan<T> data) where T : unmanaged =>
        UpdateWithJoin(MemoryMarshal.AsBytes(data));

    /// <summary>
    /// Finalizes the state and returns the default 256-bit output.
    /// </summary>
    /// <returns>The calculated 32-byte hash.</returns>
    /// <remarks>This operation is idempotent and does not prevent subsequent updates.</remarks>
    /// <exception cref="ObjectDisposedException">This instance has been disposed.</exception>
#pragma warning disable CS0465
    public Hash Finalize()
#pragma warning restore CS0465
    {
        var hash = new Hash();
        Finalize(hash.AsSpan());
        return hash;
    }

    /// <summary>
    /// Finalizes the state into an extendable output of any length.
    /// </summary>
    /// <param name="hash">The output destination.</param>
    /// <remarks>This operation is idempotent and does not prevent subsequent updates.</remarks>
    /// <exception cref="ObjectDisposedException">This instance has been disposed.</exception>
    public void Finalize(Span<byte> hash) => Finalize(0UL, hash);

    /// <summary>
    /// Finalizes the state into an extendable output starting at an arbitrary byte offset.
    /// </summary>
    /// <param name="offset">The byte offset in the BLAKE3 output stream.</param>
    /// <param name="hash">The output destination.</param>
    /// <remarks>This operation is idempotent and does not prevent subsequent updates.</remarks>
    /// <exception cref="ObjectDisposedException">This instance has been disposed.</exception>
    public void Finalize(ulong offset, Span<byte> hash)
    {
        ThrowIfDisposed();

        Span<uint> outputChainingValue = stackalloc uint[8];
        Span<uint> outputBlockWords = stackalloc uint[16];
        GetChunkOutput(outputChainingValue, outputBlockWords, out var outputCounter, out var outputBlockLength, out var outputFlags);

        Span<uint> rightChainingValue = stackalloc uint[8];
        for (var stackIndex = _stackLength - 1; stackIndex >= 0; stackIndex--)
        {
            GetOutputChainingValue(outputChainingValue, outputBlockWords, outputCounter, outputBlockLength, outputFlags, rightChainingValue);
            KeyWords.CopyTo(outputChainingValue);
            ChainingValueStack.Slice(stackIndex * ChainingValueLength, ChainingValueLength).CopyTo(outputBlockWords);
            rightChainingValue.CopyTo(outputBlockWords[8..]);
            outputCounter = 0;
            outputBlockLength = Blake3ManagedCore.BlockLength;
            outputFlags = _flags | Blake3ManagedCore.Parent;
        }

        // The default digest needs only the first eight words of the root output.
        if (BitConverter.IsLittleEndian && offset == 0 && hash.Length == Blake3.Hash.Size)
        {
            Blake3ManagedCore.Compress(outputChainingValue, outputBlockWords, 0, outputBlockLength, outputFlags | Blake3ManagedCore.Root, MemoryMarshal.Cast<byte, uint>(hash));
            return;
        }

        WriteRootOutput(outputChainingValue, outputBlockWords, outputBlockLength, outputFlags, offset, hash);
    }

    /// <summary>
    /// Finalizes the state into an extendable output starting at an arbitrary byte offset.
    /// </summary>
    /// <param name="offset">The non-negative byte offset in the BLAKE3 output stream.</param>
    /// <param name="hash">The output destination.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> is negative.</exception>
    /// <exception cref="ObjectDisposedException">This instance has been disposed.</exception>
    public void Finalize(long offset, Span<byte> hash)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        Finalize((ulong)offset, hash);
    }

    /// <summary>
    /// Clears this instance, including key material. A disposed instance cannot be reused.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(_state.AsSpan()));
        ArrayPool<uint>.Shared.Return(_state);
        _state = Array.Empty<uint>();
        if (_chainingValueStack.Length != 0)
        {
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(_chainingValueStack.AsSpan()));
            ArrayPool<uint>.Shared.Return(_chainingValueStack);
            _chainingValueStack = Array.Empty<uint>();
        }
        _chunkCounter = 0;
        _blockLength = 0;
        _blocksCompressed = 0;
        _stackLength = 0;
        _disposed = true;
    }

    private Span<uint> KeyWords => _state.AsSpan(0, ChainingValueLength);

    private Span<uint> ChunkChainingValue => _state.AsSpan(ChainingValueLength, ChainingValueLength);

    private Span<byte> Block
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => MemoryMarshal.AsBytes(_state.AsSpan(BlockOffset, BlockWords));
    }

    private Span<uint> ChainingValueStack => _chainingValueStack.AsSpan(0, StackWords);

    private int ChunkStateLength => (_blocksCompressed * Blake3ManagedCore.BlockLength) + _blockLength;

    private uint ChunkStartFlag => _blocksCompressed == 0 ? Blake3ManagedCore.ChunkStart : 0;

    private static void GetContextKey(ReadOnlySpan<byte> context, Span<uint> contextKey)
    {
        // Match Rust's String::from_utf8_lossy without re-encoding valid UTF-8.
        if (!System.Text.Unicode.Utf8.IsValid(context))
        {
            context = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(context));
        }

        var bytes = MemoryMarshal.AsBytes(contextKey);
        HashCore(context, bytes, Blake3ManagedCore.InitializationVector, Blake3ManagedCore.DeriveKeyContext);
        if (!BitConverter.IsLittleEndian)
        {
            Blake3ManagedCore.BytesToWords(bytes, contextKey);
        }
    }

    private void CompleteChunkState(Span<uint> chainingValue)
    {
        GetChunkChainingValue(chainingValue);
        var totalChunks = _chunkCounter + 1;
        AddChunkChainingValue(chainingValue, totalChunks);
        ResetChunkState(totalChunks);
    }

    private void ProcessCompleteChunks(ReadOnlySpan<byte> data, int chunkCount, Span<uint> chainingValue)
    {
        for (var chunk = 0; chunk < chunkCount; chunk++)
        {
            Blake3ManagedCore.HashChunkChainingValue(
                data.Slice(chunk * Blake3ManagedCore.ChunkLength, Blake3ManagedCore.ChunkLength),
                KeyWords,
                _chunkCounter,
                _flags,
                chainingValue);
            _chunkCounter++;
            AddChunkChainingValue(chainingValue, _chunkCounter);
        }

        ResetChunkState(_chunkCounter);
    }

    private unsafe void HashSubtreesInParallel(
        ReadOnlySpan<byte> data,
        ulong[] taskDescriptors,
        int taskCount,
        uint[] subtreeChainingValues,
        int outputSlotStride)
    {
        var workerCount = Math.Min(
            taskCount,
            Math.Min(
                Environment.ProcessorCount,
                Math.Max(1, data.Length / MinimumParallelBytesPerWorker)));
        var startingChunkCounter = _chunkCounter;
        var state = _state;
        var flags = _flags;
        var nextTask = -1;
        var options = new ParallelOptions { MaxDegreeOfParallelism = workerCount };

        fixed (byte* inputPointer = data)
        {
            var inputAddress = (nint)inputPointer;
            Parallel.For(0, workerCount, options, _ =>
            {
                var keySpan = state.AsSpan(0, ChainingValueLength);
                while (true)
                {
                    var task = System.Threading.Interlocked.Increment(ref nextTask);
                    if (task >= taskCount)
                    {
                        break;
                    }

                    var descriptor = taskDescriptors[task];
                    var offset = (int)(descriptor >> 32);
                    var taskChunks = (int)(uint)descriptor;
                    var taskByteLength = taskChunks * Blake3ManagedCore.ChunkLength;
                    var taskInput = new ReadOnlySpan<byte>((void*)(inputAddress + offset), taskByteLength);
                    Blake3ManagedCore.CompressSubtreeToChainingValue(
                        taskInput,
                        keySpan,
                        startingChunkCounter + (ulong)(offset / Blake3ManagedCore.ChunkLength),
                        flags,
                        subtreeChainingValues.AsSpan(task * outputSlotStride, ChainingValueLength));
                }
            });
        }
    }

    private void UpdateChunkState(ReadOnlySpan<byte> data)
    {
        Span<uint> blockWords = stackalloc uint[16];
        Span<uint> compressionOutput = stackalloc uint[16];

        while (!data.IsEmpty)
        {
            if (_blockLength == Blake3ManagedCore.BlockLength)
            {
                Blake3ManagedCore.BytesToWords(Block, blockWords);
                Blake3ManagedCore.Compress(
                    ChunkChainingValue,
                    blockWords,
                    _chunkCounter,
                    Blake3ManagedCore.BlockLength,
                    _flags | ChunkStartFlag,
                    compressionOutput);
                compressionOutput[..ChainingValueLength].CopyTo(ChunkChainingValue);
                _blocksCompressed++;
                _blockLength = 0;
                CryptographicOperations.ZeroMemory(Block);
            }

            var take = Math.Min(Blake3ManagedCore.BlockLength - _blockLength, data.Length);
            data[..take].CopyTo(Block[_blockLength..]);
            _blockLength += take;
            data = data[take..];
        }
    }

    private void GetChunkOutput(
        Span<uint> chainingValue,
        Span<uint> blockWords,
        out ulong counter,
        out uint blockLength,
        out uint flags)
    {
        ChunkChainingValue.CopyTo(chainingValue);
        Blake3ManagedCore.BytesToWords(Block, blockWords);
        counter = _chunkCounter;
        blockLength = (uint)_blockLength;
        flags = _flags | ChunkStartFlag | Blake3ManagedCore.ChunkEnd;
    }

    private void GetChunkChainingValue(Span<uint> chainingValue)
    {
        Span<uint> inputChainingValue = stackalloc uint[8];
        Span<uint> blockWords = stackalloc uint[16];
        GetChunkOutput(inputChainingValue, blockWords, out var counter, out var blockLength, out var flags);
        GetOutputChainingValue(inputChainingValue, blockWords, counter, blockLength, flags, chainingValue);
    }

    private static void GetOutputChainingValue(
        ReadOnlySpan<uint> inputChainingValue,
        ReadOnlySpan<uint> blockWords,
        ulong counter,
        uint blockLength,
        uint flags,
        Span<uint> chainingValue)
    {
        Span<uint> compressionOutput = stackalloc uint[16];
        Blake3ManagedCore.Compress(inputChainingValue, blockWords, counter, blockLength, flags, compressionOutput);
        compressionOutput[..8].CopyTo(chainingValue);
    }

    private void AddChunkChainingValue(ReadOnlySpan<uint> chunkChainingValue, ulong totalChunks)
    {
        Span<uint> newChainingValue = stackalloc uint[8];
        Span<uint> parentBlock = stackalloc uint[16];
        Span<uint> compressionOutput = stackalloc uint[16];
        chunkChainingValue.CopyTo(newChainingValue);

        while ((totalChunks & 1) == 0)
        {
            _stackLength--;
            ChainingValueStack.Slice(_stackLength * ChainingValueLength, ChainingValueLength).CopyTo(parentBlock);
            newChainingValue.CopyTo(parentBlock[8..]);
            Blake3ManagedCore.Compress(
                KeyWords,
                parentBlock,
                0,
                Blake3ManagedCore.BlockLength,
                _flags | Blake3ManagedCore.Parent,
                compressionOutput);
            compressionOutput[..8].CopyTo(newChainingValue);
            totalChunks >>= 1;
        }

        PushChainingValue(newChainingValue);
    }

    private void AddSubtreeChainingValue(ReadOnlySpan<uint> subtreeChainingValue, ulong totalChunks, int level)
    {
        Span<uint> newChainingValue = stackalloc uint[8];
        Span<uint> parentBlock = stackalloc uint[16];
        Span<uint> compressionOutput = stackalloc uint[16];
        subtreeChainingValue.CopyTo(newChainingValue);

        totalChunks >>= level;
        while ((totalChunks & 1) == 0)
        {
            _stackLength--;
            ChainingValueStack.Slice(_stackLength * ChainingValueLength, ChainingValueLength).CopyTo(parentBlock);
            newChainingValue.CopyTo(parentBlock[8..]);
            Blake3ManagedCore.Compress(
                KeyWords,
                parentBlock,
                0,
                Blake3ManagedCore.BlockLength,
                _flags | Blake3ManagedCore.Parent,
                compressionOutput);
            compressionOutput[..8].CopyTo(newChainingValue);
            totalChunks >>= 1;
        }

        PushChainingValue(newChainingValue);
    }

    private void PushChainingValue(ReadOnlySpan<uint> value)
    {
        // The final chunk stays in the chunk state, so single-chunk inputs never need a stack.
        if (_chainingValueStack.Length == 0)
        {
            _chainingValueStack = ArrayPool<uint>.Shared.Rent(StackWords);
        }

        value.CopyTo(ChainingValueStack.Slice(_stackLength * ChainingValueLength, ChainingValueLength));
        _stackLength++;
    }

    private void ResetChunkState(ulong chunkCounter)
    {
        KeyWords.CopyTo(ChunkChainingValue);
        CryptographicOperations.ZeroMemory(Block);
        _chunkCounter = chunkCounter;
        _blockLength = 0;
        _blocksCompressed = 0;
    }

    private static void WriteRootOutput(
        ReadOnlySpan<uint> inputChainingValue,
        ReadOnlySpan<uint> blockWords,
        uint blockLength,
        uint flags,
        ulong offset,
        Span<byte> output)
    {
        Span<uint> outputWords = stackalloc uint[16];
        Span<byte> outputBlock = stackalloc byte[Blake3ManagedCore.BlockLength];
        var outputBlockCounter = offset / Blake3ManagedCore.BlockLength;
        var offsetWithinBlock = (int)(offset % Blake3ManagedCore.BlockLength);

        while (!output.IsEmpty)
        {
            Blake3ManagedCore.Compress(
                inputChainingValue,
                blockWords,
                outputBlockCounter,
                blockLength,
                flags | Blake3ManagedCore.Root,
                outputWords);
            Blake3ManagedCore.WordsToBytes(outputWords, outputBlock);

            var take = Math.Min(Blake3ManagedCore.BlockLength - offsetWithinBlock, output.Length);
            outputBlock.Slice(offsetWithinBlock, take).CopyTo(output);
            output = output[take..];
            outputBlockCounter = unchecked(outputBlockCounter + 1);
            offsetWithinBlock = 0;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            ThrowObjectDisposedException();
        }
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowObjectDisposedException() => throw new ObjectDisposedException(nameof(Hasher));
}
