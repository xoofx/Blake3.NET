// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace Blake3;

/// <summary>
/// Coordinates managed BLAKE3 hashing and dispatches compression work to the best available
/// implementation for the current CPU.
/// </summary>
/// <remarks>
/// Implementations are grouped by partial file: scalar and portable SIMD fallbacks, x86,
/// Arm64, AVX2, and AVX-512. This file contains the shared algorithm and dispatch policy.
/// </remarks>
internal static partial class Blake3ManagedCore
{
    internal const int OutputLength = 32;
    internal const int BlockLength = 64;
    internal const int ChunkLength = 1024;
    internal const int MaximumDepth = 54;

    internal const uint ChunkStart = 1 << 0;
    internal const uint ChunkEnd = 1 << 1;
    internal const uint Parent = 1 << 2;
    internal const uint Root = 1 << 3;
    internal const uint KeyedHash = 1 << 4;
    internal const uint DeriveKeyContext = 1 << 5;
    internal const uint DeriveKeyMaterial = 1 << 6;

    internal static int SimdChunkDegree
    {
        get
        {
            if (Avx512F.IsSupported)
            {
                return 16;
            }

            if (Avx2.IsSupported || AdvSimd.Arm64.IsSupported)
            {
                return 8;
            }

            if (Sse2.IsSupported)
            {
                return 4;
            }

            var degree = Vector<uint>.Count;
            return Vector.IsHardwareAccelerated && degree is 4 or 8 ? degree : 1;
        }
    }

    internal static ReadOnlySpan<uint> InitializationVector =>
    [
        0x6A09E667u, 0xBB67AE85u, 0x3C6EF372u, 0xA54FF53Au,
        0x510E527Fu, 0x9B05688Cu, 0x1F83D9ABu, 0x5BE0CD19u,
    ];

    // The seven rows are precomputed applications of the BLAKE3 message permutation.
    private static ReadOnlySpan<byte> MessageSchedule =>
    [
         0,  1,  2,  3,  4,  5,  6,  7,  8,  9, 10, 11, 12, 13, 14, 15,
         2,  6,  3, 10,  7,  0,  4, 13,  1, 11, 12,  5,  9, 14, 15,  8,
         3,  4, 10, 12, 13,  2,  7, 14,  6,  5,  9,  0, 11, 15,  8,  1,
        10,  7, 12,  9, 14,  3, 13, 15,  4,  0, 11,  2,  5,  8,  1,  6,
        12, 13,  9, 11, 15, 10, 14,  8,  7,  2,  5,  3,  0,  1,  6,  4,
         9, 14, 11,  5,  8, 12, 15,  1, 13,  3,  0, 10,  2,  6,  4,  7,
        11, 15,  5,  0,  1,  9,  8,  6, 14, 10,  2, 12,  3,  4,  7, 13,
    ];

    [InlineArray(8)]
    private struct ChainingValueBuffer
    {
        private uint _e0;
    }

    [InlineArray(16)]
    private struct BlockWordsBuffer
    {
        private uint _e0;
    }

    [InlineArray(64)]
    private struct OutputBlockBuffer
    {
        private byte _e0;
    }

    [InlineArray(16 * 8)]
    private struct WideChainingValuesBuffer
    {
        private uint _e0;
    }

    [InlineArray(2 * 16 * 8)]
    private struct ChildChainingValuesBuffer
    {
        private uint _e0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void CopyToZeroedBlock(ref byte src, int length, ref byte dst)
    {
        if (Avx512F.IsSupported)
        {
            Unsafe.WriteUnaligned(ref dst, Vector512<byte>.Zero);
        }
        else if (Avx.IsSupported)
        {
            Unsafe.WriteUnaligned(ref dst, Vector256<byte>.Zero);
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 32), Vector256<byte>.Zero);
        }
        else
        {
            Unsafe.WriteUnaligned(ref dst, Vector128<byte>.Zero);
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 16), Vector128<byte>.Zero);
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 32), Vector128<byte>.Zero);
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 48), Vector128<byte>.Zero);
        }

        if (length >= 32)
        {
            Unsafe.WriteUnaligned(ref dst, Unsafe.ReadUnaligned<Vector256<byte>>(ref src));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, length - 32),
                Unsafe.ReadUnaligned<Vector256<byte>>(ref Unsafe.Add(ref src, length - 32)));
        }
        else if (length >= 16)
        {
            Unsafe.WriteUnaligned(ref dst, Unsafe.ReadUnaligned<Vector128<byte>>(ref src));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, length - 16),
                Unsafe.ReadUnaligned<Vector128<byte>>(ref Unsafe.Add(ref src, length - 16)));
        }
        else if (length >= 8)
        {
            Unsafe.WriteUnaligned(ref dst, Unsafe.ReadUnaligned<ulong>(ref src));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, length - 8),
                Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref src, length - 8)));
        }
        else if (length >= 4)
        {
            Unsafe.WriteUnaligned(ref dst, Unsafe.ReadUnaligned<uint>(ref src));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, length - 4),
                Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref src, length - 4)));
        }
        else if (length > 0)
        {
            dst = src;
            if (length >= 2)
            {
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, length - 2),
                    Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref src, length - 2)));
            }
        }
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Compress(
        ReadOnlySpan<uint> chainingValue,
        ReadOnlySpan<uint> blockWords,
        ulong counter,
        uint blockLength,
        uint flags,
        Span<uint> output)
    {
        // Prefer architecture-specific single-block compression, then portable SIMD, then scalar.
        if (AdvSimd.Arm64.IsSupported)
        {
            CompressScalarArm64(
                ref MemoryMarshal.GetReference(chainingValue),
                ref MemoryMarshal.GetReference(blockWords),
                counter,
                blockLength,
                flags,
                ref MemoryMarshal.GetReference(output),
                output.Length);
        }
        else if (Sse41.IsSupported)
        {
            CompressSse41(
                ref MemoryMarshal.GetReference(chainingValue),
                ref MemoryMarshal.GetReference(blockWords),
                counter,
                blockLength,
                flags,
                ref MemoryMarshal.GetReference(output),
                output.Length);
        }
        else if (Vector128.IsHardwareAccelerated)
        {
            CompressVector128(chainingValue, blockWords, counter, blockLength, flags, output);
        }
        else
        {
            CompressScalar(chainingValue, blockWords, counter, blockLength, flags, output);
        }
    }

    [SkipLocalsInit]
    internal static void HashSingleChunk(ReadOnlySpan<byte> input, Span<byte> output, ReadOnlySpan<uint> keyWords, uint mode)
    {
        if (input.Length > ChunkLength)
        {
            throw new ArgumentOutOfRangeException(nameof(input));
        }

        if (output.Length == OutputLength && BitConverter.IsLittleEndian)
        {
            if (Sse41.IsSupported)
            {
                HashChunk32Sse41(
                    ref MemoryMarshal.GetReference(keyWords),
                    ref MemoryMarshal.GetReference(input),
                    input.Length,
                    0,
                    mode,
                    ChunkEnd | Root,
                    ref Unsafe.As<byte, uint>(ref MemoryMarshal.GetReference(output)));
                return;
            }

            if (AdvSimd.Arm64.IsSupported)
            {
                HashChunk32ScalarArm64(
                    ref MemoryMarshal.GetReference(keyWords),
                    ref MemoryMarshal.GetReference(input),
                    input.Length,
                    0,
                    mode,
                    ChunkEnd | Root,
                    ref Unsafe.As<byte, uint>(ref MemoryMarshal.GetReference(output)));
                return;
            }
        }

        HashSingleChunkFallback(input, output, keyWords, mode);
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void HashSingleChunkFallback(ReadOnlySpan<byte> input, Span<byte> output, ReadOnlySpan<uint> keyWords, uint mode)
    {
        ChainingValueBuffer chainingValueBuffer;
        BlockWordsBuffer blockWordsBuffer;
        Unsafe.SkipInit(out chainingValueBuffer);
        Unsafe.SkipInit(out blockWordsBuffer);
        Span<uint> chainingValue = chainingValueBuffer;
        Span<uint> blockWords = blockWordsBuffer;
        keyWords.CopyTo(chainingValue);
        var blockFlags = mode | ChunkStart;

        while (input.Length > BlockLength)
        {
            if (BitConverter.IsLittleEndian)
            {
                // Complete little-endian blocks can be loaded directly without staging words.
                Compress(
                    chainingValue,
                    MemoryMarshal.Cast<byte, uint>(input[..BlockLength]),
                    0,
                    BlockLength,
                    blockFlags,
                    chainingValue);
            }
            else
            {
                BytesToWords(input[..BlockLength], blockWords);
                Compress(chainingValue, blockWords, 0, BlockLength, blockFlags, chainingValue);
            }

            blockFlags = mode;
            input = input[BlockLength..];
        }

        if (BitConverter.IsLittleEndian)
        {
            CopyToZeroedBlock(
                ref MemoryMarshal.GetReference(input),
                input.Length,
                ref Unsafe.As<uint, byte>(ref MemoryMarshal.GetReference(blockWords)));
        }
        else
        {
            OutputBlockBuffer finalBlockBuffer;
            Unsafe.SkipInit(out finalBlockBuffer);
            Span<byte> finalBlock = finalBlockBuffer;
            finalBlock.Clear();
            input.CopyTo(finalBlock);
            BytesToWords(finalBlock, blockWords);
        }

        var flags = ChunkEnd | Root | blockFlags;

        if (output.Length == OutputLength)
        {
            Compress(chainingValue, blockWords, 0, (uint)input.Length, flags, chainingValue);
            WordsToBytes(chainingValue, output);
            return;
        }

        BlockWordsBuffer compressionOutputBuffer;
        OutputBlockBuffer outputBlockBuffer;
        Unsafe.SkipInit(out compressionOutputBuffer);
        Unsafe.SkipInit(out outputBlockBuffer);
        Span<uint> compressionOutput = compressionOutputBuffer;
        Span<byte> outputBlock = outputBlockBuffer;
        ulong outputCounter = 0;
        while (!output.IsEmpty)
        {
            Compress(chainingValue, blockWords, outputCounter, (uint)input.Length, flags, compressionOutput);
            WordsToBytes(compressionOutput, outputBlock);
            var take = Math.Min(output.Length, outputBlock.Length);
            outputBlock[..take].CopyTo(output);
            output = output[take..];
            outputCounter++;
        }
    }

    /// <summary>
    /// Hashes a multi-chunk input while preserving a SIMD-width frontier of chaining values.
    /// </summary>
    [SkipLocalsInit]
    internal static void HashAllAtOnce(ReadOnlySpan<byte> input, Span<byte> output, ReadOnlySpan<uint> keyWords, uint mode)
    {
        if (input.Length <= ChunkLength)
        {
            throw new ArgumentOutOfRangeException(nameof(input));
        }

        WideChainingValuesBuffer chainingValuesBuffer;
        Unsafe.SkipInit(out chainingValuesBuffer);
        Span<uint> chainingValues = chainingValuesBuffer;
        var chainingValueCount = CompressSubtreeWide(input, keyWords, 0, mode, chainingValues);
        while (chainingValueCount > 2)
        {
            chainingValueCount = CompressParentsParallel(
                chainingValues,
                chainingValueCount,
                keyWords,
                mode,
                chainingValues);
        }

        if (output.Length == OutputLength && BitConverter.IsLittleEndian)
        {
            Compress(
                keyWords,
                chainingValues[..16],
                0,
                BlockLength,
                mode | Parent | Root,
                MemoryMarshal.Cast<byte, uint>(output));
            return;
        }

        WriteRootOutputFallback(chainingValues[..16], output, keyWords, mode);
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void WriteRootOutputFallback(ReadOnlySpan<uint> rootBlockWords, Span<byte> output, ReadOnlySpan<uint> keyWords, uint mode)
    {
        BlockWordsBuffer outputWordsBuffer;
        OutputBlockBuffer outputBlockBuffer;
        Unsafe.SkipInit(out outputWordsBuffer);
        Unsafe.SkipInit(out outputBlockBuffer);
        Span<uint> outputWords = outputWordsBuffer;
        Span<byte> outputBlock = outputBlockBuffer;
        ulong outputBlockCounter = 0;
        while (!output.IsEmpty)
        {
            Compress(
                keyWords,
                rootBlockWords,
                outputBlockCounter,
                BlockLength,
                mode | Parent | Root,
                outputWords);
            WordsToBytes(outputWords, outputBlock);
            var take = Math.Min(output.Length, outputBlock.Length);
            outputBlock[..take].CopyTo(output);
            output = output[take..];
            outputBlockCounter = unchecked(outputBlockCounter + 1);
        }
    }

    [SkipLocalsInit]
    internal static void CompressSubtreeToChainingValue(
        ReadOnlySpan<byte> input,
        ReadOnlySpan<uint> keyWords,
        ulong chunkCounter,
        uint flags,
        Span<uint> output)
    {
        WideChainingValuesBuffer chainingValuesBuffer;
        Unsafe.SkipInit(out chainingValuesBuffer);
        Span<uint> chainingValues = chainingValuesBuffer;
        var count = CompressSubtreeWide(input, keyWords, chunkCounter, flags, chainingValues);
        if (count == 1)
        {
            chainingValues[..8].CopyTo(output);
            return;
        }

        while (count > 2)
        {
            count = CompressParentsParallel(chainingValues, count, keyWords, flags, chainingValues);
        }

        Compress(keyWords, chainingValues[..16], 0, BlockLength, flags | Parent, output[..8]);
    }

    [SkipLocalsInit]
    private static int CompressSubtreeWide(
        ReadOnlySpan<byte> input,
        ReadOnlySpan<uint> keyWords,
        ulong chunkCounter,
        uint flags,
        Span<uint> output)
    {
        var simdDegree = SimdChunkDegree;
        if (input.Length <= simdDegree * ChunkLength)
        {
            return CompressChunksParallel(input, keyWords, chunkCounter, flags, output);
        }

        return CompressSubtreeWideSplit(input, keyWords, chunkCounter, flags, output);
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int CompressSubtreeWideSplit(
        ReadOnlySpan<byte> input,
        ReadOnlySpan<uint> keyWords,
        ulong chunkCounter,
        uint flags,
        Span<uint> output)
    {
        var simdDegree = SimdChunkDegree;
        var leftLength = LeftSubtreeLength(input.Length);
        var degree = Math.Max(simdDegree, 2);
        ChildChainingValuesBuffer childChainingValuesBuffer;
        Unsafe.SkipInit(out childChainingValuesBuffer);
        Span<uint> childChainingValues = childChainingValuesBuffer;
        var leftOutput = childChainingValues[..(degree * 8)];
        var rightOutput = childChainingValues.Slice(degree * 8, degree * 8);
        var leftCount = CompressSubtreeWide(
            input[..leftLength],
            keyWords,
            chunkCounter,
            flags,
            leftOutput);
        var rightCount = CompressSubtreeWide(
            input[leftLength..],
            keyWords,
            chunkCounter + (ulong)(leftLength / ChunkLength),
            flags,
            rightOutput);

        if (leftCount == 1)
        {
            leftOutput[..8].CopyTo(output);
            rightOutput[..8].CopyTo(output[8..]);
            return 2;
        }

        var childCount = leftCount + rightCount;
        return CompressParentsParallel(childChainingValues, childCount, keyWords, flags, output);
    }

    [SkipLocalsInit]
    private static int CompressChunksParallel(
        ReadOnlySpan<byte> input,
        ReadOnlySpan<uint> keyWords,
        ulong chunkCounter,
        uint flags,
        Span<uint> output)
    {
        var completeChunkCount = input.Length / ChunkLength;
        var chunkCount = (input.Length + ChunkLength - 1) / ChunkLength;
        var hashedChunkCount = 0;

        // The 16-way AVX-512 kernel is tried first. The platform-width dispatcher then selects
        // Arm64, AVX2, SSE2, or the portable Vector<T> implementation.
        if (Avx512F.IsSupported && completeChunkCount >= 9)
        {
            if (completeChunkCount == 16)
            {
                TryHash16Chunks(input, keyWords, chunkCounter, flags, output);
            }
            else
            {
                HashMany16Chunks(input, completeChunkCount, keyWords, chunkCounter, flags, output);
            }

            hashedChunkCount = completeChunkCount;
        }
        else if (Avx2.IsSupported && completeChunkCount is >= 5 and <= 8)
        {
            if (completeChunkCount == 8)
            {
                Hash8ChunksAvx2(input, keyWords, chunkCounter, flags, output);
            }
            else
            {
                HashMany8ChunksAvx2(input, completeChunkCount, keyWords, chunkCounter, flags, output);
            }

            hashedChunkCount = completeChunkCount;
        }
        else if (Sse2.IsSupported && completeChunkCount is >= 2 and <= 4)
        {
            if (completeChunkCount == 4)
            {
                Hash4ChunksX86(input, keyWords, chunkCounter, flags, output);
            }
            else
            {
                HashMany4ChunksX86(input, completeChunkCount, keyWords, chunkCounter, flags, output);
            }

            hashedChunkCount = completeChunkCount;
        }
        else if (AdvSimd.Arm64.IsSupported && completeChunkCount is >= 2 and <= 8)
        {
            if (completeChunkCount == 8)
            {
                Hash8ChunksArm64(input, keyWords, chunkCounter, flags, output);
            }
            else if (completeChunkCount >= 5)
            {
                HashMany8ChunksArm64(input, completeChunkCount, keyWords, chunkCounter, flags, output);
            }
            else if (completeChunkCount == 4)
            {
                Hash4ChunksArm64(input, keyWords, chunkCounter, flags, output);
            }
            else
            {
                HashMany4ChunksArm64(input, completeChunkCount, keyWords, chunkCounter, flags, output);
            }

            hashedChunkCount = completeChunkCount;
        }
        else if (completeChunkCount >= Vector<uint>.Count)
        {
            hashedChunkCount = TryHashVectorChunks(input, keyWords, chunkCounter, flags, output);
        }

        for (var chunk = hashedChunkCount; chunk < completeChunkCount; chunk++)
        {
            HashChunkChainingValue(
                input.Slice(chunk * ChunkLength, ChunkLength),
                keyWords,
                chunkCounter + (ulong)chunk,
                flags,
                output.Slice(chunk * 8, 8));
        }

        if (completeChunkCount != chunkCount)
        {
            HashChunkChainingValue(
                input[(completeChunkCount * ChunkLength)..],
                keyWords,
                chunkCounter + (ulong)completeChunkCount,
                flags,
                output.Slice(completeChunkCount * 8, 8));
        }

        return chunkCount;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int LeftSubtreeLength(int inputLength)
    {
        var halfLength = (uint)(((long)inputLength + 1) / 2);
        return (int)BitOperations.RoundUpToPowerOf2(halfLength);
    }

    [SkipLocalsInit]
    internal static void HashChunkChainingValue(
        ReadOnlySpan<byte> input,
        ReadOnlySpan<uint> keyWords,
        ulong chunkCounter,
        uint flags,
        Span<uint> output)
    {
        if (BitConverter.IsLittleEndian)
        {
            if (Sse41.IsSupported)
            {
                HashChunk32Sse41(
                    ref MemoryMarshal.GetReference(keyWords),
                    ref MemoryMarshal.GetReference(input),
                    input.Length,
                    chunkCounter,
                    flags,
                    ChunkEnd,
                    ref MemoryMarshal.GetReference(output));
                return;
            }

            if (AdvSimd.Arm64.IsSupported)
            {
                HashChunk32ScalarArm64(
                    ref MemoryMarshal.GetReference(keyWords),
                    ref MemoryMarshal.GetReference(input),
                    input.Length,
                    chunkCounter,
                    flags,
                    ChunkEnd,
                    ref MemoryMarshal.GetReference(output));
                return;
            }
        }

        ChainingValueBuffer chainingValueBuffer;
        BlockWordsBuffer blockWordsBuffer;
        Unsafe.SkipInit(out chainingValueBuffer);
        Unsafe.SkipInit(out blockWordsBuffer);
        Span<uint> chainingValue = chainingValueBuffer;
        Span<uint> blockWords = blockWordsBuffer;
        keyWords.CopyTo(chainingValue);
        var blocksCompressed = 0;

        while (input.Length > BlockLength)
        {
            var blockFlags = flags;
            if (blocksCompressed == 0)
            {
                blockFlags |= ChunkStart;
            }

            if (BitConverter.IsLittleEndian)
            {
                Compress(
                    chainingValue,
                    MemoryMarshal.Cast<byte, uint>(input[..BlockLength]),
                    chunkCounter,
                    BlockLength,
                    blockFlags,
                    chainingValue);
            }
            else
            {
                BytesToWords(input[..BlockLength], blockWords);
                Compress(chainingValue, blockWords, chunkCounter, BlockLength, blockFlags, chainingValue);
            }

            blocksCompressed++;
            input = input[BlockLength..];
        }

        if (BitConverter.IsLittleEndian)
        {
            CopyToZeroedBlock(
                ref MemoryMarshal.GetReference(input),
                input.Length,
                ref Unsafe.As<uint, byte>(ref MemoryMarshal.GetReference(blockWords)));
        }
        else
        {
            OutputBlockBuffer finalBlockBuffer;
            Unsafe.SkipInit(out finalBlockBuffer);
            Span<byte> finalBlock = finalBlockBuffer;
            finalBlock.Clear();
            input.CopyTo(finalBlock);
            BytesToWords(finalBlock, blockWords);
        }

        var finalFlags = flags | ChunkEnd;
        if (blocksCompressed == 0)
        {
            finalFlags |= ChunkStart;
        }

        Compress(chainingValue, blockWords, chunkCounter, (uint)input.Length, finalFlags, output);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void BytesToWords(ReadOnlySpan<byte> bytes, Span<uint> words)
    {
        if (BitConverter.IsLittleEndian)
        {
            MemoryMarshal.Cast<byte, uint>(bytes)[..words.Length].CopyTo(words);
            return;
        }

        for (var index = 0; index < words.Length; index++)
        {
            words[index] = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(index * sizeof(uint), sizeof(uint)));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WordsToBytes(ReadOnlySpan<uint> words, Span<byte> bytes)
    {
        if (BitConverter.IsLittleEndian)
        {
            MemoryMarshal.AsBytes(words).CopyTo(bytes);
            return;
        }

        for (var index = 0; index < words.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.Slice(index * sizeof(uint), sizeof(uint)), words[index]);
        }
    }

    [SkipLocalsInit]
    private static int CompressParentsParallel(
        ReadOnlySpan<uint> childChainingValues,
        int childCount,
        ReadOnlySpan<uint> keyWords,
        uint flags,
        Span<uint> output)
    {
        var parentCount = childCount / 2;

        if (parentCount == 1)
        {
            Compress(keyWords, childChainingValues[..16], 0, BlockLength, flags | Parent, output[..8]);
        }
        else if (Avx512F.IsSupported && parentCount >= 9 &&
            TryCompress16Parents(childChainingValues, parentCount, keyWords, flags, output))
        {
        }
        else if (AdvSimd.Arm64.IsSupported &&
            (parentCount > 4
                ? TryCompress8ParentsArm64(childChainingValues, parentCount, keyWords, flags, output)
                : TryCompress4ParentsArm64(childChainingValues, parentCount, keyWords, flags, output)))
        {
        }
        else if (Avx2.IsSupported &&
            TryCompress8Parents(childChainingValues, parentCount, keyWords, flags, output))
        {
        }
        else if (Sse2.IsSupported &&
            TryCompressParentsX86(childChainingValues, parentCount, keyWords, flags, output))
        {
        }
        else if (Vector.IsHardwareAccelerated &&
            Vector<uint>.Count is 4 or 8 &&
            parentCount <= Vector<uint>.Count)
        {
            CompressParentsVector(childChainingValues, parentCount, keyWords, flags, output);
        }
        else
        {
            CompressParentsScalar(childChainingValues, parentCount, keyWords, flags, output);
        }

        if ((childCount & 1) != 0)
        {
            childChainingValues.Slice((childCount - 1) * 8, 8)
                .CopyTo(output.Slice(parentCount * 8, 8));
            parentCount++;
        }

        return parentCount;
    }

}
