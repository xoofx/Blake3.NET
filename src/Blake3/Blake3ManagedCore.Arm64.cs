// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;

namespace Blake3;

internal static partial class Blake3ManagedCore
{
    [SkipLocalsInit]
    internal static void HashChunk32ScalarArm64(
        ref uint keyWord,
        ref byte input,
        int inputLength,
        ulong counter,
        uint flags,
        uint endFlags,
        ref uint outputWord)
    {
        var cv0 = keyWord;
        var cv1 = Unsafe.Add(ref keyWord, 1);
        var cv2 = Unsafe.Add(ref keyWord, 2);
        var cv3 = Unsafe.Add(ref keyWord, 3);
        var cv4 = Unsafe.Add(ref keyWord, 4);
        var cv5 = Unsafe.Add(ref keyWord, 5);
        var cv6 = Unsafe.Add(ref keyWord, 6);
        var cv7 = Unsafe.Add(ref keyWord, 7);
        var blockFlags = flags | ChunkStart;
        BlockWordsBuffer blockBuffer;
        Unsafe.SkipInit(out blockBuffer);

        while (true)
        {
            ref var blockWord = ref Unsafe.As<BlockWordsBuffer, uint>(ref blockBuffer);
            uint blockLen = BlockLength;
            var currentFlags = blockFlags;
            var isLast = inputLength <= BlockLength;
            if (isLast)
            {
                currentFlags |= endFlags;
                blockLen = (uint)inputLength;
                if (inputLength < BlockLength)
                {
                    CopyToZeroedBlock(ref input, inputLength, ref Unsafe.As<uint, byte>(ref blockWord));
                }
                else
                {
                    blockWord = ref Unsafe.As<byte, uint>(ref input);
                }
            }
            else
            {
                blockWord = ref Unsafe.As<byte, uint>(ref input);
            }

            CompressBlockScalarArm64(
                ref cv0, ref cv1, ref cv2, ref cv3,
                ref cv4, ref cv5, ref cv6, ref cv7,
                out var v8, out var v9, out var v10, out var v11,
                out var v12, out var v13, out var v14, out var v15,
                ref blockWord,
                counter,
                blockLen,
                currentFlags);
            cv0 ^= v8;
            cv1 ^= v9;
            cv2 ^= v10;
            cv3 ^= v11;
            cv4 ^= v12;
            cv5 ^= v13;
            cv6 ^= v14;
            cv7 ^= v15;

            if (isLast)
            {
                outputWord = cv0;
                Unsafe.Add(ref outputWord, 1) = cv1;
                Unsafe.Add(ref outputWord, 2) = cv2;
                Unsafe.Add(ref outputWord, 3) = cv3;
                Unsafe.Add(ref outputWord, 4) = cv4;
                Unsafe.Add(ref outputWord, 5) = cv5;
                Unsafe.Add(ref outputWord, 6) = cv6;
                Unsafe.Add(ref outputWord, 7) = cv7;
                return;
            }

            blockFlags = flags;
            input = ref Unsafe.Add(ref input, BlockLength);
            inputLength -= BlockLength;
        }
    }

    [SkipLocalsInit]
    private static void CompressScalarArm64(
        ref uint chainingValueWord,
        ref uint message,
        ulong counter,
        uint blockLength,
        uint flags,
        ref uint outputWord,
        int outputLength)
    {
        var v0 = chainingValueWord;
        var v1 = Unsafe.Add(ref chainingValueWord, 1);
        var v2 = Unsafe.Add(ref chainingValueWord, 2);
        var v3 = Unsafe.Add(ref chainingValueWord, 3);
        var v4 = Unsafe.Add(ref chainingValueWord, 4);
        var v5 = Unsafe.Add(ref chainingValueWord, 5);
        var v6 = Unsafe.Add(ref chainingValueWord, 6);
        var v7 = Unsafe.Add(ref chainingValueWord, 7);

        CompressBlockScalarArm64(
            ref v0, ref v1, ref v2, ref v3,
            ref v4, ref v5, ref v6, ref v7,
            out var v8, out var v9, out var v10, out var v11,
            out var v12, out var v13, out var v14, out var v15,
            ref message,
            counter,
            blockLength,
            flags);

        outputWord = v0 ^ v8;
        Unsafe.Add(ref outputWord, 1) = v1 ^ v9;
        Unsafe.Add(ref outputWord, 2) = v2 ^ v10;
        Unsafe.Add(ref outputWord, 3) = v3 ^ v11;
        Unsafe.Add(ref outputWord, 4) = v4 ^ v12;
        Unsafe.Add(ref outputWord, 5) = v5 ^ v13;
        Unsafe.Add(ref outputWord, 6) = v6 ^ v14;
        Unsafe.Add(ref outputWord, 7) = v7 ^ v15;
        if (outputLength >= 16)
        {
            Unsafe.Add(ref outputWord, 8) = v8 ^ chainingValueWord;
            Unsafe.Add(ref outputWord, 9) = v9 ^ Unsafe.Add(ref chainingValueWord, 1);
            Unsafe.Add(ref outputWord, 10) = v10 ^ Unsafe.Add(ref chainingValueWord, 2);
            Unsafe.Add(ref outputWord, 11) = v11 ^ Unsafe.Add(ref chainingValueWord, 3);
            Unsafe.Add(ref outputWord, 12) = v12 ^ Unsafe.Add(ref chainingValueWord, 4);
            Unsafe.Add(ref outputWord, 13) = v13 ^ Unsafe.Add(ref chainingValueWord, 5);
            Unsafe.Add(ref outputWord, 14) = v14 ^ Unsafe.Add(ref chainingValueWord, 6);
            Unsafe.Add(ref outputWord, 15) = v15 ^ Unsafe.Add(ref chainingValueWord, 7);
        }
    }

    // Interleave the four independent mixes in a column or diagonal step so the
    // processor can issue work from other lanes while a dependent operation completes.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void MixFourScalarArm64(
        ref uint a0, ref uint a1, ref uint a2, ref uint a3,
        ref uint b0, ref uint b1, ref uint b2, ref uint b3,
        ref uint c0, ref uint c1, ref uint c2, ref uint c3,
        ref uint d0, ref uint d1, ref uint d2, ref uint d3,
        ref uint message,
        int x0, int y0, int x1, int y1, int x2, int y2, int x3, int y3)
    {
        a0 += Unsafe.Add(ref message, x0);
        a1 += Unsafe.Add(ref message, x1);
        a2 += Unsafe.Add(ref message, x2);
        a3 += Unsafe.Add(ref message, x3);
        a0 += b0;
        a1 += b1;
        a2 += b2;
        a3 += b3;
        d0 = BitOperations.RotateRight(d0 ^ a0, 16);
        d1 = BitOperations.RotateRight(d1 ^ a1, 16);
        d2 = BitOperations.RotateRight(d2 ^ a2, 16);
        d3 = BitOperations.RotateRight(d3 ^ a3, 16);
        c0 += d0;
        c1 += d1;
        c2 += d2;
        c3 += d3;
        b0 = BitOperations.RotateRight(b0 ^ c0, 12);
        b1 = BitOperations.RotateRight(b1 ^ c1, 12);
        b2 = BitOperations.RotateRight(b2 ^ c2, 12);
        b3 = BitOperations.RotateRight(b3 ^ c3, 12);

        a0 += Unsafe.Add(ref message, y0);
        a1 += Unsafe.Add(ref message, y1);
        a2 += Unsafe.Add(ref message, y2);
        a3 += Unsafe.Add(ref message, y3);
        a0 += b0;
        a1 += b1;
        a2 += b2;
        a3 += b3;
        d0 = BitOperations.RotateRight(d0 ^ a0, 8);
        d1 = BitOperations.RotateRight(d1 ^ a1, 8);
        d2 = BitOperations.RotateRight(d2 ^ a2, 8);
        d3 = BitOperations.RotateRight(d3 ^ a3, 8);
        c0 += d0;
        c1 += d1;
        c2 += d2;
        c3 += d3;
        b0 = BitOperations.RotateRight(b0 ^ c0, 7);
        b1 = BitOperations.RotateRight(b1 ^ c1, 7);
        b2 = BitOperations.RotateRight(b2 ^ c2, 7);
        b3 = BitOperations.RotateRight(b3 ^ c3, 7);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void CompressBlockScalarArm64(
        ref uint v0, ref uint v1, ref uint v2, ref uint v3,
        ref uint v4, ref uint v5, ref uint v6, ref uint v7,
        out uint v8, out uint v9, out uint v10, out uint v11,
        out uint v12, out uint v13, out uint v14, out uint v15,
        ref uint message,
        ulong counter,
        uint blockLength,
        uint flags)
    {
        v8 = 0x6A09E667u;
        v9 = 0xBB67AE85u;
        v10 = 0x3C6EF372u;
        v11 = 0xA54FF53Au;
        v12 = (uint)counter;
        v13 = (uint)(counter >> 32);
        v14 = blockLength;
        v15 = flags;

        // Round 0
        MixFourScalarArm64(
            ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            ref message, 0, 1, 2, 3, 4, 5, 6, 7);
        MixFourScalarArm64(
            ref v0, ref v1, ref v2, ref v3, ref v5, ref v6, ref v7, ref v4,
            ref v10, ref v11, ref v8, ref v9, ref v15, ref v12, ref v13, ref v14,
            ref message, 8, 9, 10, 11, 12, 13, 14, 15);

        // Round 1
        MixFourScalarArm64(
            ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            ref message, 2, 6, 3, 10, 7, 0, 4, 13);
        MixFourScalarArm64(
            ref v0, ref v1, ref v2, ref v3, ref v5, ref v6, ref v7, ref v4,
            ref v10, ref v11, ref v8, ref v9, ref v15, ref v12, ref v13, ref v14,
            ref message, 1, 11, 12, 5, 9, 14, 15, 8);

        // Round 2
        MixFourScalarArm64(
            ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            ref message, 3, 4, 10, 12, 13, 2, 7, 14);
        MixFourScalarArm64(
            ref v0, ref v1, ref v2, ref v3, ref v5, ref v6, ref v7, ref v4,
            ref v10, ref v11, ref v8, ref v9, ref v15, ref v12, ref v13, ref v14,
            ref message, 6, 5, 9, 0, 11, 15, 8, 1);

        // Round 3
        MixFourScalarArm64(
            ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            ref message, 10, 7, 12, 9, 14, 3, 13, 15);
        MixFourScalarArm64(
            ref v0, ref v1, ref v2, ref v3, ref v5, ref v6, ref v7, ref v4,
            ref v10, ref v11, ref v8, ref v9, ref v15, ref v12, ref v13, ref v14,
            ref message, 4, 0, 11, 2, 5, 8, 1, 6);

        // Round 4
        MixFourScalarArm64(
            ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            ref message, 12, 13, 9, 11, 15, 10, 14, 8);
        MixFourScalarArm64(
            ref v0, ref v1, ref v2, ref v3, ref v5, ref v6, ref v7, ref v4,
            ref v10, ref v11, ref v8, ref v9, ref v15, ref v12, ref v13, ref v14,
            ref message, 7, 2, 5, 3, 0, 1, 6, 4);

        // Round 5
        MixFourScalarArm64(
            ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            ref message, 9, 14, 11, 5, 8, 12, 15, 1);
        MixFourScalarArm64(
            ref v0, ref v1, ref v2, ref v3, ref v5, ref v6, ref v7, ref v4,
            ref v10, ref v11, ref v8, ref v9, ref v15, ref v12, ref v13, ref v14,
            ref message, 13, 3, 0, 10, 2, 6, 4, 7);

        // Round 6
        MixFourScalarArm64(
            ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            ref message, 11, 15, 5, 0, 1, 9, 8, 6);
        MixFourScalarArm64(
            ref v0, ref v1, ref v2, ref v3, ref v5, ref v6, ref v7, ref v4,
            ref v10, ref v11, ref v8, ref v9, ref v15, ref v12, ref v13, ref v14,
            ref message, 14, 10, 2, 12, 3, 4, 7, 13);
    }

    private static ReadOnlySpan<byte> RotateRight8MaskArm64Bytes =>
    [
        1, 2, 3, 0, 5, 6, 7, 4, 9, 10, 11, 8, 13, 14, 15, 12,
    ];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void LoadAndTranspose4Arm64(
        ref uint inputWord,
        ref Vector128<uint> messageWord)
    {
        Transpose4StoreArm64(
            Vector128.LoadUnsafe(ref inputWord),
            Vector128.LoadUnsafe(ref inputWord, 256),
            Vector128.LoadUnsafe(ref inputWord, 512),
            Vector128.LoadUnsafe(ref inputWord, 768),
            ref messageWord);
        Transpose4StoreArm64(
            Vector128.LoadUnsafe(ref inputWord, 4),
            Vector128.LoadUnsafe(ref inputWord, 256 + 4),
            Vector128.LoadUnsafe(ref inputWord, 512 + 4),
            Vector128.LoadUnsafe(ref inputWord, 768 + 4),
            ref Unsafe.Add(ref messageWord, 4));
        Transpose4StoreArm64(
            Vector128.LoadUnsafe(ref inputWord, 8),
            Vector128.LoadUnsafe(ref inputWord, 256 + 8),
            Vector128.LoadUnsafe(ref inputWord, 512 + 8),
            Vector128.LoadUnsafe(ref inputWord, 768 + 8),
            ref Unsafe.Add(ref messageWord, 8));
        Transpose4StoreArm64(
            Vector128.LoadUnsafe(ref inputWord, 12),
            Vector128.LoadUnsafe(ref inputWord, 256 + 12),
            Vector128.LoadUnsafe(ref inputWord, 512 + 12),
            Vector128.LoadUnsafe(ref inputWord, 768 + 12),
            ref Unsafe.Add(ref messageWord, 12));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Transpose4StoreArm64(
        Vector128<uint> row0,
        Vector128<uint> row1,
        Vector128<uint> row2,
        Vector128<uint> row3,
        ref Vector128<uint> dst)
    {
        var row01Low = AdvSimd.Arm64.ZipLow(row0, row1);
        var row01High = AdvSimd.Arm64.ZipHigh(row0, row1);
        var row23Low = AdvSimd.Arm64.ZipLow(row2, row3);
        var row23High = AdvSimd.Arm64.ZipHigh(row2, row3);
        dst = AdvSimd.Arm64.ZipLow(row01Low.AsUInt64(), row23Low.AsUInt64()).AsUInt32();
        Unsafe.Add(ref dst, 1) = AdvSimd.Arm64.ZipHigh(row01Low.AsUInt64(), row23Low.AsUInt64()).AsUInt32();
        Unsafe.Add(ref dst, 2) = AdvSimd.Arm64.ZipLow(row01High.AsUInt64(), row23High.AsUInt64()).AsUInt32();
        Unsafe.Add(ref dst, 3) = AdvSimd.Arm64.ZipHigh(row01High.AsUInt64(), row23High.AsUInt64()).AsUInt32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StoreTransposed4Arm64(
        Vector128<uint> cv0, Vector128<uint> cv1, Vector128<uint> cv2, Vector128<uint> cv3,
        Vector128<uint> cv4, Vector128<uint> cv5, Vector128<uint> cv6, Vector128<uint> cv7,
        ref uint outputWord,
        int count)
    {
        var r01L = AdvSimd.Arm64.ZipLow(cv0, cv1);
        var r01H = AdvSimd.Arm64.ZipHigh(cv0, cv1);
        var r23L = AdvSimd.Arm64.ZipLow(cv2, cv3);
        var r23H = AdvSimd.Arm64.ZipHigh(cv2, cv3);
        var lo0 = AdvSimd.Arm64.ZipLow(r01L.AsUInt64(), r23L.AsUInt64()).AsUInt32();
        var lo1 = AdvSimd.Arm64.ZipHigh(r01L.AsUInt64(), r23L.AsUInt64()).AsUInt32();
        var lo2 = AdvSimd.Arm64.ZipLow(r01H.AsUInt64(), r23H.AsUInt64()).AsUInt32();
        var lo3 = AdvSimd.Arm64.ZipHigh(r01H.AsUInt64(), r23H.AsUInt64()).AsUInt32();

        var r45L = AdvSimd.Arm64.ZipLow(cv4, cv5);
        var r45H = AdvSimd.Arm64.ZipHigh(cv4, cv5);
        var r67L = AdvSimd.Arm64.ZipLow(cv6, cv7);
        var r67H = AdvSimd.Arm64.ZipHigh(cv6, cv7);
        var hi0 = AdvSimd.Arm64.ZipLow(r45L.AsUInt64(), r67L.AsUInt64()).AsUInt32();
        var hi1 = AdvSimd.Arm64.ZipHigh(r45L.AsUInt64(), r67L.AsUInt64()).AsUInt32();
        var hi2 = AdvSimd.Arm64.ZipLow(r45H.AsUInt64(), r67H.AsUInt64()).AsUInt32();
        var hi3 = AdvSimd.Arm64.ZipHigh(r45H.AsUInt64(), r67H.AsUInt64()).AsUInt32();

        lo0.StoreUnsafe(ref outputWord);
        hi0.StoreUnsafe(ref outputWord, 4);
        if (count > 1)
        {
            lo1.StoreUnsafe(ref outputWord, 8);
            hi1.StoreUnsafe(ref outputWord, 12);
            if (count > 2)
            {
                lo2.StoreUnsafe(ref outputWord, 16);
                hi2.StoreUnsafe(ref outputWord, 20);
                if (count > 3)
                {
                    lo3.StoreUnsafe(ref outputWord, 24);
                    hi3.StoreUnsafe(ref outputWord, 28);
                }
            }
        }
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static int Hash8ChunksArm64(
        ReadOnlySpan<byte> input,
        ReadOnlySpan<uint> keyWords,
        ulong chunkCounter,
        uint flags,
        Span<uint> output)
    {
        const int Degree = 8;
        var inputWords = MemoryMarshal.Cast<byte, uint>(input[..(Degree * ChunkLength)]);
        Vector128x16 messageBufferA;
        Vector128x16 messageBufferB;
        Vector128x4 row3BufferA;
        Vector128x4 row3BufferB;
        Unsafe.SkipInit(out messageBufferA);
        Unsafe.SkipInit(out messageBufferB);
        Unsafe.SkipInit(out row3BufferA);
        Unsafe.SkipInit(out row3BufferB);
        ref var inputWordA = ref MemoryMarshal.GetReference(inputWords);
        Hash8ChunksArm64Core(
            ref inputWordA,
            ref Unsafe.Add(ref inputWordA, 4 * 256),
            ref MemoryMarshal.GetReference(keyWords),
            chunkCounter,
            flags,
            ref MemoryMarshal.GetReference(output),
            ref Unsafe.As<Vector128x16, Vector128<uint>>(ref messageBufferA),
            ref Unsafe.As<Vector128x16, Vector128<uint>>(ref messageBufferB),
            ref Unsafe.As<Vector128x4, Vector128<uint>>(ref row3BufferA),
            ref Unsafe.As<Vector128x4, Vector128<uint>>(ref row3BufferB));
        return Degree;
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void Hash8ChunksArm64Core(
        ref uint inputWordA,
        ref uint inputWordB,
        ref uint keyWord,
        ulong chunkCounter,
        uint flags,
        ref uint outputWord,
        ref Vector128<uint> messageWordA,
        ref Vector128<uint> messageWordB,
        ref Vector128<uint> row3A,
        ref Vector128<uint> row3B)
    {
        var cvA0 = Vector128.Create(keyWord);
        var cvA1 = Vector128.Create(Unsafe.Add(ref keyWord, 1));
        var cvA2 = Vector128.Create(Unsafe.Add(ref keyWord, 2));
        var cvA3 = Vector128.Create(Unsafe.Add(ref keyWord, 3));
        var cvA4 = Vector128.Create(Unsafe.Add(ref keyWord, 4));
        var cvA5 = Vector128.Create(Unsafe.Add(ref keyWord, 5));
        var cvA6 = Vector128.Create(Unsafe.Add(ref keyWord, 6));
        var cvA7 = Vector128.Create(Unsafe.Add(ref keyWord, 7));

        var cvB0 = cvA0;
        var cvB1 = cvA1;
        var cvB2 = cvA2;
        var cvB3 = cvA3;
        var cvB4 = cvA4;
        var cvB5 = cvA5;
        var cvB6 = cvA6;
        var cvB7 = cvA7;

        var counterLowA = Vector128.Create((uint)chunkCounter) + Vector128.Create(0u, 1u, 2u, 3u);
        var counterLowB = counterLowA + Vector128.Create(4u);
        var counterHighA = Vector128.Create((uint)(chunkCounter >> 32));
        var counterHighB = counterHighA;
        if ((uint)chunkCounter > uint.MaxValue - 7)
        {
            counterHighA = Vector128.Create(
                (uint)(chunkCounter >> 32), (uint)((chunkCounter + 1) >> 32),
                (uint)((chunkCounter + 2) >> 32), (uint)((chunkCounter + 3) >> 32));
            counterHighB = Vector128.Create(
                (uint)((chunkCounter + 4) >> 32), (uint)((chunkCounter + 5) >> 32),
                (uint)((chunkCounter + 6) >> 32), (uint)((chunkCounter + 7) >> 32));
        }

        var rot8Mask = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(RotateRight8MaskArm64Bytes));

        for (var block = 0; block < ChunkLength / BlockLength; block++)
        {
            LoadAndTranspose4Arm64(ref inputWordA, ref messageWordA);
            LoadAndTranspose4Arm64(ref inputWordB, ref messageWordB);
            inputWordA = ref Unsafe.Add(ref inputWordA, 16);
            inputWordB = ref Unsafe.Add(ref inputWordB, 16);
            var blockFlags = flags;
            if (block == 0)
            {
                blockFlags |= ChunkStart;
            }

            if (block == (ChunkLength / BlockLength) - 1)
            {
                blockFlags |= ChunkEnd;
            }

            Compress8Arm64Core(
                ref cvA0, ref cvA1, ref cvA2, ref cvA3, ref cvA4, ref cvA5, ref cvA6, ref cvA7,
                ref cvB0, ref cvB1, ref cvB2, ref cvB3, ref cvB4, ref cvB5, ref cvB6, ref cvB7,
                ref messageWordA, ref messageWordB,
                ref row3A, ref row3B,
                counterLowA, counterHighA, counterLowB, counterHighB,
                blockFlags, rot8Mask);
        }

        StoreTransposed4Arm64(cvA0, cvA1, cvA2, cvA3, cvA4, cvA5, cvA6, cvA7, ref outputWord, 4);
        StoreTransposed4Arm64(cvB0, cvB1, cvB2, cvB3, cvB4, cvB5, cvB6, cvB7, ref Unsafe.Add(ref outputWord, 32), 4);
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void HashMany8ChunksArm64(
        ReadOnlySpan<byte> input,
        int chunkCount,
        ReadOnlySpan<uint> keyWords,
        ulong chunkCounter,
        uint flags,
        Span<uint> output)
    {
        var inputWords = MemoryMarshal.Cast<byte, uint>(input[..(chunkCount * ChunkLength)]);
        Vector128x16 messageBufferA;
        Vector128x16 messageBufferB;
        Vector128x4 row3BufferA;
        Vector128x4 row3BufferB;
        Unsafe.SkipInit(out messageBufferA);
        Unsafe.SkipInit(out messageBufferB);
        Unsafe.SkipInit(out row3BufferA);
        Unsafe.SkipInit(out row3BufferB);
        HashMany8ChunksArm64Core(
            ref MemoryMarshal.GetReference(inputWords),
            chunkCount,
            ref MemoryMarshal.GetReference(keyWords),
            chunkCounter,
            flags,
            ref MemoryMarshal.GetReference(output),
            ref Unsafe.As<Vector128x16, Vector128<uint>>(ref messageBufferA),
            ref Unsafe.As<Vector128x16, Vector128<uint>>(ref messageBufferB),
            ref Unsafe.As<Vector128x4, Vector128<uint>>(ref row3BufferA),
            ref Unsafe.As<Vector128x4, Vector128<uint>>(ref row3BufferB));
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void HashMany8ChunksArm64Core(
        ref uint inputWordA,
        int chunkCount,
        ref uint keyWord,
        ulong chunkCounter,
        uint flags,
        ref uint outputWord,
        ref Vector128<uint> messageWordA,
        ref Vector128<uint> messageWordB,
        ref Vector128<uint> row3A,
        ref Vector128<uint> row3B)
    {
        ref var p4 = ref Unsafe.Add(ref inputWordA, 4 * 256);
        ref var p5 = ref chunkCount > 5 ? ref Unsafe.Add(ref inputWordA, 5 * 256) : ref p4;
        ref var p6 = ref chunkCount > 6 ? ref Unsafe.Add(ref inputWordA, 6 * 256) : ref p4;
        ref var p7 = ref chunkCount > 7 ? ref Unsafe.Add(ref inputWordA, 7 * 256) : ref p4;

        var cvA0 = Vector128.Create(keyWord);
        var cvA1 = Vector128.Create(Unsafe.Add(ref keyWord, 1));
        var cvA2 = Vector128.Create(Unsafe.Add(ref keyWord, 2));
        var cvA3 = Vector128.Create(Unsafe.Add(ref keyWord, 3));
        var cvA4 = Vector128.Create(Unsafe.Add(ref keyWord, 4));
        var cvA5 = Vector128.Create(Unsafe.Add(ref keyWord, 5));
        var cvA6 = Vector128.Create(Unsafe.Add(ref keyWord, 6));
        var cvA7 = Vector128.Create(Unsafe.Add(ref keyWord, 7));

        var cvB0 = cvA0;
        var cvB1 = cvA1;
        var cvB2 = cvA2;
        var cvB3 = cvA3;
        var cvB4 = cvA4;
        var cvB5 = cvA5;
        var cvB6 = cvA6;
        var cvB7 = cvA7;

        var counterLowA = Vector128.Create((uint)chunkCounter) + Vector128.Create(0u, 1u, 2u, 3u);
        var counterLowB = counterLowA + Vector128.Create(4u);
        var counterHighA = Vector128.Create((uint)(chunkCounter >> 32));
        var counterHighB = counterHighA;
        if ((uint)chunkCounter > uint.MaxValue - 7)
        {
            counterHighA = Vector128.Create(
                (uint)(chunkCounter >> 32), (uint)((chunkCounter + 1) >> 32),
                (uint)((chunkCounter + 2) >> 32), (uint)((chunkCounter + 3) >> 32));
            counterHighB = Vector128.Create(
                (uint)((chunkCounter + 4) >> 32), (uint)((chunkCounter + 5) >> 32),
                (uint)((chunkCounter + 6) >> 32), (uint)((chunkCounter + 7) >> 32));
        }

        var rot8Mask = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(RotateRight8MaskArm64Bytes));

        for (var block = 0; block < ChunkLength / BlockLength; block++)
        {
            LoadAndTranspose4Arm64(ref inputWordA, ref messageWordA);
            var wordOffset = (nuint)(block * 16);
            Transpose4StoreArm64(
                Vector128.LoadUnsafe(ref p4, wordOffset),
                Vector128.LoadUnsafe(ref p5, wordOffset),
                Vector128.LoadUnsafe(ref p6, wordOffset),
                Vector128.LoadUnsafe(ref p7, wordOffset),
                ref messageWordB);
            Transpose4StoreArm64(
                Vector128.LoadUnsafe(ref p4, wordOffset + 4),
                Vector128.LoadUnsafe(ref p5, wordOffset + 4),
                Vector128.LoadUnsafe(ref p6, wordOffset + 4),
                Vector128.LoadUnsafe(ref p7, wordOffset + 4),
                ref Unsafe.Add(ref messageWordB, 4));
            Transpose4StoreArm64(
                Vector128.LoadUnsafe(ref p4, wordOffset + 8),
                Vector128.LoadUnsafe(ref p5, wordOffset + 8),
                Vector128.LoadUnsafe(ref p6, wordOffset + 8),
                Vector128.LoadUnsafe(ref p7, wordOffset + 8),
                ref Unsafe.Add(ref messageWordB, 8));
            Transpose4StoreArm64(
                Vector128.LoadUnsafe(ref p4, wordOffset + 12),
                Vector128.LoadUnsafe(ref p5, wordOffset + 12),
                Vector128.LoadUnsafe(ref p6, wordOffset + 12),
                Vector128.LoadUnsafe(ref p7, wordOffset + 12),
                ref Unsafe.Add(ref messageWordB, 12));

            inputWordA = ref Unsafe.Add(ref inputWordA, 16);
            var blockFlags = flags;
            if (block == 0)
            {
                blockFlags |= ChunkStart;
            }

            if (block == (ChunkLength / BlockLength) - 1)
            {
                blockFlags |= ChunkEnd;
            }

            Compress8Arm64Core(
                ref cvA0, ref cvA1, ref cvA2, ref cvA3, ref cvA4, ref cvA5, ref cvA6, ref cvA7,
                ref cvB0, ref cvB1, ref cvB2, ref cvB3, ref cvB4, ref cvB5, ref cvB6, ref cvB7,
                ref messageWordA, ref messageWordB,
                ref row3A, ref row3B,
                counterLowA, counterHighA, counterLowB, counterHighB,
                blockFlags, rot8Mask);
        }

        StoreTransposed4Arm64(cvA0, cvA1, cvA2, cvA3, cvA4, cvA5, cvA6, cvA7, ref outputWord, 4);
        StoreTransposed4Arm64(cvB0, cvB1, cvB2, cvB3, cvB4, cvB5, cvB6, cvB7, ref Unsafe.Add(ref outputWord, 32), chunkCount - 4);
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static int Hash4ChunksArm64(
        ReadOnlySpan<byte> input,
        ReadOnlySpan<uint> keyWords,
        ulong chunkCounter,
        uint flags,
        Span<uint> output)
    {
        const int Degree = 4;
        var inputWords = MemoryMarshal.Cast<byte, uint>(input[..(Degree * ChunkLength)]);
        Vector128x16 messageBuffer;
        Unsafe.SkipInit(out messageBuffer);
        ref var messageWord = ref Unsafe.As<Vector128x16, Vector128<uint>>(ref messageBuffer);
        ref var inputWord = ref MemoryMarshal.GetReference(inputWords);
        ref var keyWord = ref MemoryMarshal.GetReference(keyWords);

        var cv0 = Vector128.Create(keyWord);
        var cv1 = Vector128.Create(Unsafe.Add(ref keyWord, 1));
        var cv2 = Vector128.Create(Unsafe.Add(ref keyWord, 2));
        var cv3 = Vector128.Create(Unsafe.Add(ref keyWord, 3));
        var cv4 = Vector128.Create(Unsafe.Add(ref keyWord, 4));
        var cv5 = Vector128.Create(Unsafe.Add(ref keyWord, 5));
        var cv6 = Vector128.Create(Unsafe.Add(ref keyWord, 6));
        var cv7 = Vector128.Create(Unsafe.Add(ref keyWord, 7));

        var counterLow = Vector128.Create((uint)chunkCounter) + Vector128.Create(0u, 1u, 2u, 3u);
        var counterHigh = Vector128.Create((uint)(chunkCounter >> 32));
        if ((uint)chunkCounter > uint.MaxValue - 3)
        {
            counterHigh = Vector128.Create(
                (uint)(chunkCounter >> 32), (uint)((chunkCounter + 1) >> 32),
                (uint)((chunkCounter + 2) >> 32), (uint)((chunkCounter + 3) >> 32));
        }

        var rot8Mask = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(RotateRight8MaskArm64Bytes));

        for (var block = 0; block < ChunkLength / BlockLength; block++)
        {
            LoadAndTranspose4Arm64(ref inputWord, ref messageWord);
            inputWord = ref Unsafe.Add(ref inputWord, 16);
            var blockFlags = flags;
            if (block == 0)
            {
                blockFlags |= ChunkStart;
            }

            if (block == (ChunkLength / BlockLength) - 1)
            {
                blockFlags |= ChunkEnd;
            }

            Compress4Arm64Core(
                ref cv0, ref cv1, ref cv2, ref cv3, ref cv4, ref cv5, ref cv6, ref cv7,
                ref messageWord, counterLow, counterHigh, blockFlags, rot8Mask);
        }

        StoreTransposed4Arm64(cv0, cv1, cv2, cv3, cv4, cv5, cv6, cv7, ref MemoryMarshal.GetReference(output), Degree);
        return Degree;
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void HashMany4ChunksArm64(
        ReadOnlySpan<byte> input,
        int chunkCount,
        ReadOnlySpan<uint> keyWords,
        ulong chunkCounter,
        uint flags,
        Span<uint> output)
    {
        var inputWords = MemoryMarshal.Cast<byte, uint>(input[..(chunkCount * ChunkLength)]);
        Vector128x16 messageBuffer;
        Unsafe.SkipInit(out messageBuffer);
        ref var messageWord = ref Unsafe.As<Vector128x16, Vector128<uint>>(ref messageBuffer);
        ref var p0 = ref MemoryMarshal.GetReference(inputWords);
        ref var p1 = ref chunkCount > 1 ? ref Unsafe.Add(ref p0, 256) : ref p0;
        ref var p2 = ref chunkCount > 2 ? ref Unsafe.Add(ref p0, 512) : ref p0;
        ref var p3 = ref chunkCount > 3 ? ref Unsafe.Add(ref p0, 768) : ref p0;
        ref var keyWord = ref MemoryMarshal.GetReference(keyWords);

        var cv0 = Vector128.Create(keyWord);
        var cv1 = Vector128.Create(Unsafe.Add(ref keyWord, 1));
        var cv2 = Vector128.Create(Unsafe.Add(ref keyWord, 2));
        var cv3 = Vector128.Create(Unsafe.Add(ref keyWord, 3));
        var cv4 = Vector128.Create(Unsafe.Add(ref keyWord, 4));
        var cv5 = Vector128.Create(Unsafe.Add(ref keyWord, 5));
        var cv6 = Vector128.Create(Unsafe.Add(ref keyWord, 6));
        var cv7 = Vector128.Create(Unsafe.Add(ref keyWord, 7));

        var counterLow = Vector128.Create((uint)chunkCounter) + Vector128.Create(0u, 1u, 2u, 3u);
        var counterHigh = Vector128.Create((uint)(chunkCounter >> 32));
        if ((uint)chunkCounter > uint.MaxValue - 3)
        {
            counterHigh = Vector128.Create(
                (uint)(chunkCounter >> 32), (uint)((chunkCounter + 1) >> 32),
                (uint)((chunkCounter + 2) >> 32), (uint)((chunkCounter + 3) >> 32));
        }

        var rot8Mask = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(RotateRight8MaskArm64Bytes));

        for (var block = 0; block < ChunkLength / BlockLength; block++)
        {
            var wordOffset = (nuint)(block * 16);
            Transpose4StoreArm64(
                Vector128.LoadUnsafe(ref p0, wordOffset),
                Vector128.LoadUnsafe(ref p1, wordOffset),
                Vector128.LoadUnsafe(ref p2, wordOffset),
                Vector128.LoadUnsafe(ref p3, wordOffset),
                ref messageWord);
            Transpose4StoreArm64(
                Vector128.LoadUnsafe(ref p0, wordOffset + 4),
                Vector128.LoadUnsafe(ref p1, wordOffset + 4),
                Vector128.LoadUnsafe(ref p2, wordOffset + 4),
                Vector128.LoadUnsafe(ref p3, wordOffset + 4),
                ref Unsafe.Add(ref messageWord, 4));
            Transpose4StoreArm64(
                Vector128.LoadUnsafe(ref p0, wordOffset + 8),
                Vector128.LoadUnsafe(ref p1, wordOffset + 8),
                Vector128.LoadUnsafe(ref p2, wordOffset + 8),
                Vector128.LoadUnsafe(ref p3, wordOffset + 8),
                ref Unsafe.Add(ref messageWord, 8));
            Transpose4StoreArm64(
                Vector128.LoadUnsafe(ref p0, wordOffset + 12),
                Vector128.LoadUnsafe(ref p1, wordOffset + 12),
                Vector128.LoadUnsafe(ref p2, wordOffset + 12),
                Vector128.LoadUnsafe(ref p3, wordOffset + 12),
                ref Unsafe.Add(ref messageWord, 12));

            var blockFlags = flags;
            if (block == 0)
            {
                blockFlags |= ChunkStart;
            }

            if (block == (ChunkLength / BlockLength) - 1)
            {
                blockFlags |= ChunkEnd;
            }

            Compress4Arm64Core(
                ref cv0, ref cv1, ref cv2, ref cv3, ref cv4, ref cv5, ref cv6, ref cv7,
                ref messageWord, counterLow, counterHigh, blockFlags, rot8Mask);
        }

        StoreTransposed4Arm64(cv0, cv1, cv2, cv3, cv4, cv5, cv6, cv7, ref MemoryMarshal.GetReference(output), chunkCount);
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static bool TryCompress8ParentsArm64(
        ReadOnlySpan<uint> childChainingValues,
        int parentCount,
        ReadOnlySpan<uint> keyWords,
        uint flags,
        Span<uint> output)
    {
        if (!AdvSimd.Arm64.IsSupported || parentCount is < 5 or > 8)
        {
            return false;
        }

        Vector128x16 messageBufferA;
        Vector128x16 messageBufferB;
        Vector128x4 row3BufferA;
        Vector128x4 row3BufferB;
        Unsafe.SkipInit(out messageBufferA);
        Unsafe.SkipInit(out messageBufferB);
        Unsafe.SkipInit(out row3BufferA);
        Unsafe.SkipInit(out row3BufferB);
        Compress8ParentsArm64Core(
            ref MemoryMarshal.GetReference(childChainingValues),
            parentCount,
            ref MemoryMarshal.GetReference(keyWords),
            flags,
            ref MemoryMarshal.GetReference(output),
            ref Unsafe.As<Vector128x16, Vector128<uint>>(ref messageBufferA),
            ref Unsafe.As<Vector128x16, Vector128<uint>>(ref messageBufferB),
            ref Unsafe.As<Vector128x4, Vector128<uint>>(ref row3BufferA),
            ref Unsafe.As<Vector128x4, Vector128<uint>>(ref row3BufferB));
        return true;
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void Compress8ParentsArm64Core(
        ref uint childWord,
        int parentCount,
        ref uint keyWord,
        uint flags,
        ref uint outputWord,
        ref Vector128<uint> messageWordA,
        ref Vector128<uint> messageWordB,
        ref Vector128<uint> row3A,
        ref Vector128<uint> row3B)
    {
        var cvA0 = Vector128.Create(keyWord);
        var cvA1 = Vector128.Create(Unsafe.Add(ref keyWord, 1));
        var cvA2 = Vector128.Create(Unsafe.Add(ref keyWord, 2));
        var cvA3 = Vector128.Create(Unsafe.Add(ref keyWord, 3));
        var cvA4 = Vector128.Create(Unsafe.Add(ref keyWord, 4));
        var cvA5 = Vector128.Create(Unsafe.Add(ref keyWord, 5));
        var cvA6 = Vector128.Create(Unsafe.Add(ref keyWord, 6));
        var cvA7 = Vector128.Create(Unsafe.Add(ref keyWord, 7));

        var cvB0 = cvA0;
        var cvB1 = cvA1;
        var cvB2 = cvA2;
        var cvB3 = cvA3;
        var cvB4 = cvA4;
        var cvB5 = cvA5;
        var cvB6 = cvA6;
        var cvB7 = cvA7;

        Transpose4StoreArm64(
            Vector128.LoadUnsafe(ref childWord, 0), Vector128.LoadUnsafe(ref childWord, 16),
            Vector128.LoadUnsafe(ref childWord, 32), Vector128.LoadUnsafe(ref childWord, 48),
            ref messageWordA);
        Transpose4StoreArm64(
            Vector128.LoadUnsafe(ref childWord, 4), Vector128.LoadUnsafe(ref childWord, 20),
            Vector128.LoadUnsafe(ref childWord, 36), Vector128.LoadUnsafe(ref childWord, 52),
            ref Unsafe.Add(ref messageWordA, 4));
        Transpose4StoreArm64(
            Vector128.LoadUnsafe(ref childWord, 8), Vector128.LoadUnsafe(ref childWord, 24),
            Vector128.LoadUnsafe(ref childWord, 40), Vector128.LoadUnsafe(ref childWord, 56),
            ref Unsafe.Add(ref messageWordA, 8));
        Transpose4StoreArm64(
            Vector128.LoadUnsafe(ref childWord, 12), Vector128.LoadUnsafe(ref childWord, 28),
            Vector128.LoadUnsafe(ref childWord, 44), Vector128.LoadUnsafe(ref childWord, 60),
            ref Unsafe.Add(ref messageWordA, 12));

        ref var p4 = ref Unsafe.Add(ref childWord, 64);
        ref var p5 = ref parentCount > 5 ? ref Unsafe.Add(ref childWord, 80) : ref p4;
        ref var p6 = ref parentCount > 6 ? ref Unsafe.Add(ref childWord, 96) : ref p4;
        ref var p7 = ref parentCount > 7 ? ref Unsafe.Add(ref childWord, 112) : ref p4;

        Transpose4StoreArm64(
            Vector128.LoadUnsafe(ref p4), Vector128.LoadUnsafe(ref p5),
            Vector128.LoadUnsafe(ref p6), Vector128.LoadUnsafe(ref p7),
            ref messageWordB);
        Transpose4StoreArm64(
            Vector128.LoadUnsafe(ref p4, 4), Vector128.LoadUnsafe(ref p5, 4),
            Vector128.LoadUnsafe(ref p6, 4), Vector128.LoadUnsafe(ref p7, 4),
            ref Unsafe.Add(ref messageWordB, 4));
        Transpose4StoreArm64(
            Vector128.LoadUnsafe(ref p4, 8), Vector128.LoadUnsafe(ref p5, 8),
            Vector128.LoadUnsafe(ref p6, 8), Vector128.LoadUnsafe(ref p7, 8),
            ref Unsafe.Add(ref messageWordB, 8));
        Transpose4StoreArm64(
            Vector128.LoadUnsafe(ref p4, 12), Vector128.LoadUnsafe(ref p5, 12),
            Vector128.LoadUnsafe(ref p6, 12), Vector128.LoadUnsafe(ref p7, 12),
            ref Unsafe.Add(ref messageWordB, 12));

        var zero = Vector128<uint>.Zero;
        var rot8Mask = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(RotateRight8MaskArm64Bytes));
        Compress8Arm64Core(
            ref cvA0, ref cvA1, ref cvA2, ref cvA3, ref cvA4, ref cvA5, ref cvA6, ref cvA7,
            ref cvB0, ref cvB1, ref cvB2, ref cvB3, ref cvB4, ref cvB5, ref cvB6, ref cvB7,
            ref messageWordA, ref messageWordB,
            ref row3A, ref row3B,
            zero, zero, zero, zero,
            flags | Parent, rot8Mask);

        StoreTransposed4Arm64(cvA0, cvA1, cvA2, cvA3, cvA4, cvA5, cvA6, cvA7, ref outputWord, 4);
        StoreTransposed4Arm64(cvB0, cvB1, cvB2, cvB3, cvB4, cvB5, cvB6, cvB7, ref Unsafe.Add(ref outputWord, 32), parentCount - 4);
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static bool TryCompress4ParentsArm64(
        ReadOnlySpan<uint> childChainingValues,
        int parentCount,
        ReadOnlySpan<uint> keyWords,
        uint flags,
        Span<uint> output)
    {
        if (!AdvSimd.Arm64.IsSupported || parentCount is < 1 or > 4)
        {
            return false;
        }

        Vector128x16 messageBuffer;
        Unsafe.SkipInit(out messageBuffer);
        ref var messageWord = ref Unsafe.As<Vector128x16, Vector128<uint>>(ref messageBuffer);
        ref var childWord = ref MemoryMarshal.GetReference(childChainingValues);
        ref var keyWord = ref MemoryMarshal.GetReference(keyWords);
        ref var outputWord = ref MemoryMarshal.GetReference(output);

        var cv0 = Vector128.Create(keyWord);
        var cv1 = Vector128.Create(Unsafe.Add(ref keyWord, 1));
        var cv2 = Vector128.Create(Unsafe.Add(ref keyWord, 2));
        var cv3 = Vector128.Create(Unsafe.Add(ref keyWord, 3));
        var cv4 = Vector128.Create(Unsafe.Add(ref keyWord, 4));
        var cv5 = Vector128.Create(Unsafe.Add(ref keyWord, 5));
        var cv6 = Vector128.Create(Unsafe.Add(ref keyWord, 6));
        var cv7 = Vector128.Create(Unsafe.Add(ref keyWord, 7));

        ref var p0 = ref childWord;
        ref var p1 = ref parentCount > 1 ? ref Unsafe.Add(ref childWord, 16) : ref childWord;
        ref var p2 = ref parentCount > 2 ? ref Unsafe.Add(ref childWord, 32) : ref childWord;
        ref var p3 = ref parentCount > 3 ? ref Unsafe.Add(ref childWord, 48) : ref childWord;

        Transpose4StoreArm64(
            Vector128.LoadUnsafe(ref p0), Vector128.LoadUnsafe(ref p1),
            Vector128.LoadUnsafe(ref p2), Vector128.LoadUnsafe(ref p3),
            ref messageWord);
        Transpose4StoreArm64(
            Vector128.LoadUnsafe(ref p0, 4), Vector128.LoadUnsafe(ref p1, 4),
            Vector128.LoadUnsafe(ref p2, 4), Vector128.LoadUnsafe(ref p3, 4),
            ref Unsafe.Add(ref messageWord, 4));
        Transpose4StoreArm64(
            Vector128.LoadUnsafe(ref p0, 8), Vector128.LoadUnsafe(ref p1, 8),
            Vector128.LoadUnsafe(ref p2, 8), Vector128.LoadUnsafe(ref p3, 8),
            ref Unsafe.Add(ref messageWord, 8));
        Transpose4StoreArm64(
            Vector128.LoadUnsafe(ref p0, 12), Vector128.LoadUnsafe(ref p1, 12),
            Vector128.LoadUnsafe(ref p2, 12), Vector128.LoadUnsafe(ref p3, 12),
            ref Unsafe.Add(ref messageWord, 12));

        var zero = Vector128<uint>.Zero;
        var rot8Mask = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(RotateRight8MaskArm64Bytes));
        Compress4Arm64Core(
            ref cv0, ref cv1, ref cv2, ref cv3, ref cv4, ref cv5, ref cv6, ref cv7,
            ref messageWord, zero, zero, flags | Parent, rot8Mask);

        StoreTransposed4Arm64(cv0, cv1, cv2, cv3, cv4, cv5, cv6, cv7, ref outputWord, parentCount);
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Compress4Arm64Core(
        ref Vector128<uint> v0, ref Vector128<uint> v1, ref Vector128<uint> v2, ref Vector128<uint> v3,
        ref Vector128<uint> v4, ref Vector128<uint> v5, ref Vector128<uint> v6, ref Vector128<uint> v7,
        ref Vector128<uint> message,
        Vector128<uint> counterLow,
        Vector128<uint> counterHigh,
        uint flags,
        Vector128<byte> rot8Mask)
    {
        var v8 = Vector128.Create(0x6A09E667u);
        var v9 = Vector128.Create(0xBB67AE85u);
        var v10 = Vector128.Create(0x3C6EF372u);
        var v11 = Vector128.Create(0xA54FF53Au);
        var v12 = counterLow;
        var v13 = counterHigh;
        var v14 = Vector128.Create((uint)BlockLength);
        var v15 = Vector128.Create(flags);

        // Round 0
        HalfRoundArm64(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            ref message, 0, 1, 2, 3, 4, 5, 6, 7, rot8Mask);
        HalfRoundArm64(ref v0, ref v1, ref v2, ref v3, ref v5, ref v6, ref v7, ref v4,
            ref v10, ref v11, ref v8, ref v9, ref v15, ref v12, ref v13, ref v14,
            ref message, 8, 9, 10, 11, 12, 13, 14, 15, rot8Mask);

        // Round 1
        HalfRoundArm64(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            ref message, 2, 6, 3, 10, 7, 0, 4, 13, rot8Mask);
        HalfRoundArm64(ref v0, ref v1, ref v2, ref v3, ref v5, ref v6, ref v7, ref v4,
            ref v10, ref v11, ref v8, ref v9, ref v15, ref v12, ref v13, ref v14,
            ref message, 1, 11, 12, 5, 9, 14, 15, 8, rot8Mask);

        // Round 2
        HalfRoundArm64(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            ref message, 3, 4, 10, 12, 13, 2, 7, 14, rot8Mask);
        HalfRoundArm64(ref v0, ref v1, ref v2, ref v3, ref v5, ref v6, ref v7, ref v4,
            ref v10, ref v11, ref v8, ref v9, ref v15, ref v12, ref v13, ref v14,
            ref message, 6, 5, 9, 0, 11, 15, 8, 1, rot8Mask);

        // Round 3
        HalfRoundArm64(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            ref message, 10, 7, 12, 9, 14, 3, 13, 15, rot8Mask);
        HalfRoundArm64(ref v0, ref v1, ref v2, ref v3, ref v5, ref v6, ref v7, ref v4,
            ref v10, ref v11, ref v8, ref v9, ref v15, ref v12, ref v13, ref v14,
            ref message, 4, 0, 11, 2, 5, 8, 1, 6, rot8Mask);

        // Round 4
        HalfRoundArm64(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            ref message, 12, 13, 9, 11, 15, 10, 14, 8, rot8Mask);
        HalfRoundArm64(ref v0, ref v1, ref v2, ref v3, ref v5, ref v6, ref v7, ref v4,
            ref v10, ref v11, ref v8, ref v9, ref v15, ref v12, ref v13, ref v14,
            ref message, 7, 2, 5, 3, 0, 1, 6, 4, rot8Mask);

        // Round 5
        HalfRoundArm64(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            ref message, 9, 14, 11, 5, 8, 12, 15, 1, rot8Mask);
        HalfRoundArm64(ref v0, ref v1, ref v2, ref v3, ref v5, ref v6, ref v7, ref v4,
            ref v10, ref v11, ref v8, ref v9, ref v15, ref v12, ref v13, ref v14,
            ref message, 13, 3, 0, 10, 2, 6, 4, 7, rot8Mask);

        // Round 6
        HalfRoundArm64(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            ref message, 11, 15, 5, 0, 1, 9, 8, 6, rot8Mask);
        HalfRoundArm64(ref v0, ref v1, ref v2, ref v3, ref v5, ref v6, ref v7, ref v4,
            ref v10, ref v11, ref v8, ref v9, ref v15, ref v12, ref v13, ref v14,
            ref message, 14, 10, 2, 12, 3, 4, 7, 13, rot8Mask);

        v0 ^= v8;
        v1 ^= v9;
        v2 ^= v10;
        v3 ^= v11;
        v4 ^= v12;
        v5 ^= v13;
        v6 ^= v14;
        v7 ^= v15;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void HalfRoundArm64(
        ref Vector128<uint> a0, ref Vector128<uint> a1, ref Vector128<uint> a2, ref Vector128<uint> a3,
        ref Vector128<uint> b0, ref Vector128<uint> b1, ref Vector128<uint> b2, ref Vector128<uint> b3,
        ref Vector128<uint> c0, ref Vector128<uint> c1, ref Vector128<uint> c2, ref Vector128<uint> c3,
        ref Vector128<uint> d0, ref Vector128<uint> d1, ref Vector128<uint> d2, ref Vector128<uint> d3,
        ref Vector128<uint> message,
        int mx0, int my0, int mx1, int my1, int mx2, int my2, int mx3, int my3,
        Vector128<byte> rot8Mask)
    {
        a0 += Unsafe.Add(ref message, mx0);
        a1 += Unsafe.Add(ref message, mx1);
        a2 += Unsafe.Add(ref message, mx2);
        a3 += Unsafe.Add(ref message, mx3);
        a0 += b0;
        a1 += b1;
        a2 += b2;
        a3 += b3;
        d0 = AdvSimd.ReverseElement16(d0 ^ a0);
        d1 = AdvSimd.ReverseElement16(d1 ^ a1);
        d2 = AdvSimd.ReverseElement16(d2 ^ a2);
        d3 = AdvSimd.ReverseElement16(d3 ^ a3);
        c0 += d0;
        c1 += d1;
        c2 += d2;
        c3 += d3;
        b0 = RotateRight12Arm64(b0 ^ c0);
        b1 = RotateRight12Arm64(b1 ^ c1);
        b2 = RotateRight12Arm64(b2 ^ c2);
        b3 = RotateRight12Arm64(b3 ^ c3);
        a0 += Unsafe.Add(ref message, my0);
        a1 += Unsafe.Add(ref message, my1);
        a2 += Unsafe.Add(ref message, my2);
        a3 += Unsafe.Add(ref message, my3);
        a0 += b0;
        a1 += b1;
        a2 += b2;
        a3 += b3;
        d0 = RotateRight8Arm64(d0 ^ a0, rot8Mask);
        d1 = RotateRight8Arm64(d1 ^ a1, rot8Mask);
        d2 = RotateRight8Arm64(d2 ^ a2, rot8Mask);
        d3 = RotateRight8Arm64(d3 ^ a3, rot8Mask);
        c0 += d0;
        c1 += d1;
        c2 += d2;
        c3 += d3;
        b0 = RotateRight7Arm64(b0 ^ c0);
        b1 = RotateRight7Arm64(b1 ^ c1);
        b2 = RotateRight7Arm64(b2 ^ c2);
        b3 = RotateRight7Arm64(b3 ^ c3);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void RoundWithRow3Arm64(
        ref Vector128<uint> v0, ref Vector128<uint> v1, ref Vector128<uint> v2, ref Vector128<uint> v3,
        ref Vector128<uint> v4, ref Vector128<uint> v5, ref Vector128<uint> v6, ref Vector128<uint> v7,
        ref Vector128<uint> v8, ref Vector128<uint> v9, ref Vector128<uint> v10, ref Vector128<uint> v11,
        ref Vector128<uint> row3,
        ref Vector128<uint> message,
        int m0, int m1, int m2, int m3, int m4, int m5, int m6, int m7,
        int m8, int m9, int m10, int m11, int m12, int m13, int m14, int m15,
        Vector128<byte> rot8Mask)
    {
        var v12 = row3;
        var v13 = Unsafe.Add(ref row3, 1);
        var v14 = Unsafe.Add(ref row3, 2);
        var v15 = Unsafe.Add(ref row3, 3);
        HalfRoundArm64(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            ref message, m0, m1, m2, m3, m4, m5, m6, m7, rot8Mask);
        HalfRoundArm64(ref v0, ref v1, ref v2, ref v3, ref v5, ref v6, ref v7, ref v4,
            ref v10, ref v11, ref v8, ref v9, ref v15, ref v12, ref v13, ref v14,
            ref message, m8, m9, m10, m11, m12, m13, m14, m15, rot8Mask);
        row3 = v12;
        Unsafe.Add(ref row3, 1) = v13;
        Unsafe.Add(ref row3, 2) = v14;
        Unsafe.Add(ref row3, 3) = v15;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Compress8Arm64Core(
        ref Vector128<uint> a0, ref Vector128<uint> a1, ref Vector128<uint> a2, ref Vector128<uint> a3,
        ref Vector128<uint> a4, ref Vector128<uint> a5, ref Vector128<uint> a6, ref Vector128<uint> a7,
        ref Vector128<uint> b0, ref Vector128<uint> b1, ref Vector128<uint> b2, ref Vector128<uint> b3,
        ref Vector128<uint> b4, ref Vector128<uint> b5, ref Vector128<uint> b6, ref Vector128<uint> b7,
        ref Vector128<uint> messageA,
        ref Vector128<uint> messageB,
        ref Vector128<uint> row3A,
        ref Vector128<uint> row3B,
        Vector128<uint> counterLowA,
        Vector128<uint> counterHighA,
        Vector128<uint> counterLowB,
        Vector128<uint> counterHighB,
        uint flags,
        Vector128<byte> rot8Mask)
    {
        var iv0 = Vector128.Create(0x6A09E667u);
        var iv1 = Vector128.Create(0xBB67AE85u);
        var iv2 = Vector128.Create(0x3C6EF372u);
        var iv3 = Vector128.Create(0xA54FF53Au);
        var blockLenVec = Vector128.Create((uint)BlockLength);
        var flagsVec = Vector128.Create(flags);

        var a8 = iv0;
        var a9 = iv1;
        var a10 = iv2;
        var a11 = iv3;
        row3A = counterLowA;
        Unsafe.Add(ref row3A, 1) = counterHighA;
        Unsafe.Add(ref row3A, 2) = blockLenVec;
        Unsafe.Add(ref row3A, 3) = flagsVec;

        var b8 = iv0;
        var b9 = iv1;
        var b10 = iv2;
        var b11 = iv3;
        row3B = counterLowB;
        Unsafe.Add(ref row3B, 1) = counterHighB;
        Unsafe.Add(ref row3B, 2) = blockLenVec;
        Unsafe.Add(ref row3B, 3) = flagsVec;

        // Round 0
        RoundWithRow3Arm64(ref a0, ref a1, ref a2, ref a3, ref a4, ref a5, ref a6, ref a7,
            ref a8, ref a9, ref a10, ref a11, ref row3A, ref messageA,
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, rot8Mask);
        RoundWithRow3Arm64(ref b0, ref b1, ref b2, ref b3, ref b4, ref b5, ref b6, ref b7,
            ref b8, ref b9, ref b10, ref b11, ref row3B, ref messageB,
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, rot8Mask);

        // Round 1
        RoundWithRow3Arm64(ref a0, ref a1, ref a2, ref a3, ref a4, ref a5, ref a6, ref a7,
            ref a8, ref a9, ref a10, ref a11, ref row3A, ref messageA,
            2, 6, 3, 10, 7, 0, 4, 13, 1, 11, 12, 5, 9, 14, 15, 8, rot8Mask);
        RoundWithRow3Arm64(ref b0, ref b1, ref b2, ref b3, ref b4, ref b5, ref b6, ref b7,
            ref b8, ref b9, ref b10, ref b11, ref row3B, ref messageB,
            2, 6, 3, 10, 7, 0, 4, 13, 1, 11, 12, 5, 9, 14, 15, 8, rot8Mask);

        // Round 2
        RoundWithRow3Arm64(ref a0, ref a1, ref a2, ref a3, ref a4, ref a5, ref a6, ref a7,
            ref a8, ref a9, ref a10, ref a11, ref row3A, ref messageA,
            3, 4, 10, 12, 13, 2, 7, 14, 6, 5, 9, 0, 11, 15, 8, 1, rot8Mask);
        RoundWithRow3Arm64(ref b0, ref b1, ref b2, ref b3, ref b4, ref b5, ref b6, ref b7,
            ref b8, ref b9, ref b10, ref b11, ref row3B, ref messageB,
            3, 4, 10, 12, 13, 2, 7, 14, 6, 5, 9, 0, 11, 15, 8, 1, rot8Mask);

        // Round 3
        RoundWithRow3Arm64(ref a0, ref a1, ref a2, ref a3, ref a4, ref a5, ref a6, ref a7,
            ref a8, ref a9, ref a10, ref a11, ref row3A, ref messageA,
            10, 7, 12, 9, 14, 3, 13, 15, 4, 0, 11, 2, 5, 8, 1, 6, rot8Mask);
        RoundWithRow3Arm64(ref b0, ref b1, ref b2, ref b3, ref b4, ref b5, ref b6, ref b7,
            ref b8, ref b9, ref b10, ref b11, ref row3B, ref messageB,
            10, 7, 12, 9, 14, 3, 13, 15, 4, 0, 11, 2, 5, 8, 1, 6, rot8Mask);

        // Round 4
        RoundWithRow3Arm64(ref a0, ref a1, ref a2, ref a3, ref a4, ref a5, ref a6, ref a7,
            ref a8, ref a9, ref a10, ref a11, ref row3A, ref messageA,
            12, 13, 9, 11, 15, 10, 14, 8, 7, 2, 5, 3, 0, 1, 6, 4, rot8Mask);
        RoundWithRow3Arm64(ref b0, ref b1, ref b2, ref b3, ref b4, ref b5, ref b6, ref b7,
            ref b8, ref b9, ref b10, ref b11, ref row3B, ref messageB,
            12, 13, 9, 11, 15, 10, 14, 8, 7, 2, 5, 3, 0, 1, 6, 4, rot8Mask);

        // Round 5
        RoundWithRow3Arm64(ref a0, ref a1, ref a2, ref a3, ref a4, ref a5, ref a6, ref a7,
            ref a8, ref a9, ref a10, ref a11, ref row3A, ref messageA,
            9, 14, 11, 5, 8, 12, 15, 1, 13, 3, 0, 10, 2, 6, 4, 7, rot8Mask);
        RoundWithRow3Arm64(ref b0, ref b1, ref b2, ref b3, ref b4, ref b5, ref b6, ref b7,
            ref b8, ref b9, ref b10, ref b11, ref row3B, ref messageB,
            9, 14, 11, 5, 8, 12, 15, 1, 13, 3, 0, 10, 2, 6, 4, 7, rot8Mask);

        // Round 6
        {
            var a12 = row3A;
            var a13 = Unsafe.Add(ref row3A, 1);
            var a14 = Unsafe.Add(ref row3A, 2);
            var a15 = Unsafe.Add(ref row3A, 3);
            HalfRoundArm64(ref a0, ref a1, ref a2, ref a3, ref a4, ref a5, ref a6, ref a7,
                ref a8, ref a9, ref a10, ref a11, ref a12, ref a13, ref a14, ref a15,
                ref messageA, 11, 15, 5, 0, 1, 9, 8, 6, rot8Mask);
            HalfRoundArm64(ref a0, ref a1, ref a2, ref a3, ref a5, ref a6, ref a7, ref a4,
                ref a10, ref a11, ref a8, ref a9, ref a15, ref a12, ref a13, ref a14,
                ref messageA, 14, 10, 2, 12, 3, 4, 7, 13, rot8Mask);
            a0 ^= a8;
            a1 ^= a9;
            a2 ^= a10;
            a3 ^= a11;
            a4 ^= a12;
            a5 ^= a13;
            a6 ^= a14;
            a7 ^= a15;
        }

        {
            var b12 = row3B;
            var b13 = Unsafe.Add(ref row3B, 1);
            var b14 = Unsafe.Add(ref row3B, 2);
            var b15 = Unsafe.Add(ref row3B, 3);
            HalfRoundArm64(ref b0, ref b1, ref b2, ref b3, ref b4, ref b5, ref b6, ref b7,
                ref b8, ref b9, ref b10, ref b11, ref b12, ref b13, ref b14, ref b15,
                ref messageB, 11, 15, 5, 0, 1, 9, 8, 6, rot8Mask);
            HalfRoundArm64(ref b0, ref b1, ref b2, ref b3, ref b5, ref b6, ref b7, ref b4,
                ref b10, ref b11, ref b8, ref b9, ref b15, ref b12, ref b13, ref b14,
                ref messageB, 14, 10, 2, 12, 3, 4, 7, 13, rot8Mask);
            b0 ^= b8;
            b1 ^= b9;
            b2 ^= b10;
            b3 ^= b11;
            b4 ^= b12;
            b5 ^= b13;
            b6 ^= b14;
            b7 ^= b15;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> RotateRight12Arm64(Vector128<uint> value) =>
        AdvSimd.ShiftRightAndInsert(AdvSimd.ShiftLeftLogical(value, 20), value, 12);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> RotateRight8Arm64(Vector128<uint> value, Vector128<byte> mask) =>
        AdvSimd.Arm64.VectorTableLookup(value.AsByte(), mask).AsUInt32();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> RotateRight7Arm64(Vector128<uint> value) =>
        AdvSimd.ShiftRightAndInsert(AdvSimd.ShiftLeftLogical(value, 25), value, 7);
}
