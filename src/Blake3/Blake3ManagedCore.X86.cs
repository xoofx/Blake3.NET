// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace Blake3;

internal static partial class Blake3ManagedCore
{
    [SkipLocalsInit]
    internal static void HashChunk32Sse41(
        ref uint keyWord,
        ref byte input,
        int inputLength,
        ulong counter,
        uint flags,
        uint endFlags,
        ref uint outputWord)
    {
        var cv0 = Vector128.LoadUnsafe(ref keyWord);
        var cv1 = Vector128.LoadUnsafe(ref keyWord, 4);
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

            CompressBlockSse41(
                cv0,
                cv1,
                ref blockWord,
                counter,
                blockLen,
                currentFlags,
                out var row0,
                out var row1,
                out var row2,
                out var row3);
            cv0 = row0 ^ row2;
            cv1 = row1 ^ row3;

            if (isLast)
            {
                cv0.StoreUnsafe(ref outputWord);
                cv1.StoreUnsafe(ref outputWord, 4);
                return;
            }

            blockFlags = flags;
            input = ref Unsafe.Add(ref input, BlockLength);
            inputLength -= BlockLength;
        }
    }

    [SkipLocalsInit]
    private static void CompressSse41(
        ref uint chainingValueWord,
        ref uint blockWord,
        ulong counter,
        uint blockLength,
        uint flags,
        ref uint outputWord,
        int outputLength)
    {
        var initialRow0 = Vector128.LoadUnsafe(ref chainingValueWord);
        var initialRow1 = Vector128.LoadUnsafe(ref chainingValueWord, 4);
        CompressBlockSse41(
            initialRow0,
            initialRow1,
            ref blockWord,
            counter,
            blockLength,
            flags,
            out var row0,
            out var row1,
            out var row2,
            out var row3);

        (row0 ^ row2).StoreUnsafe(ref outputWord);
        (row1 ^ row3).StoreUnsafe(ref outputWord, 4);
        if (outputLength >= 16)
        {
            (row2 ^ initialRow0).StoreUnsafe(ref outputWord, 8);
            (row3 ^ initialRow1).StoreUnsafe(ref outputWord, 12);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void CompressBlockSse41(
        Vector128<uint> row0,
        Vector128<uint> row1,
        ref uint blockWord,
        ulong counter,
        uint blockLength,
        uint flags,
        out Vector128<uint> outRow0,
        out Vector128<uint> outRow1,
        out Vector128<uint> outRow2,
        out Vector128<uint> outRow3)
    {
        var row2 = Vector128.Create(0x6A09E667u, 0xBB67AE85u, 0x3C6EF372u, 0xA54FF53Au);
        var row3 = Vector128.Create((uint)counter, (uint)(counter >> 32), blockLength, flags);
        var message0 = Vector128.LoadUnsafe(ref blockWord);
        var message1 = Vector128.LoadUnsafe(ref blockWord, 4);
        var message2 = Vector128.LoadUnsafe(ref blockWord, 8);
        var message3 = Vector128.LoadUnsafe(ref blockWord, 12);

        var permuted0 = Sse.Shuffle(message0.AsSingle(), message1.AsSingle(), 0x88).AsUInt32();
        var permuted1 = Sse.Shuffle(message0.AsSingle(), message1.AsSingle(), 0xDD).AsUInt32();
        Mix(ref row0, ref row1, ref row2, ref row3, permuted0, permuted1);
        DiagonalizeSse41(ref row0, ref row2, ref row3);
        var permuted2 = Sse2.Shuffle(
            Sse.Shuffle(message2.AsSingle(), message3.AsSingle(), 0x88).AsUInt32(),
            0x93);
        var permuted3 = Sse2.Shuffle(
            Sse.Shuffle(message2.AsSingle(), message3.AsSingle(), 0xDD).AsUInt32(),
            0x93);
        Mix(ref row0, ref row1, ref row2, ref row3, permuted2, permuted3);
        UndiagonalizeSse41(ref row0, ref row2, ref row3);
        message0 = permuted0;
        message1 = permuted1;
        message2 = permuted2;
        message3 = permuted3;

        // Keep the fixed round count explicit. This matches the reference implementation and lets
        // the JIT schedule across round boundaries without a loop branch in every compression.
        PermuteMessageAndRoundSse41(ref row0, ref row1, ref row2, ref row3,
            ref message0, ref message1, ref message2, ref message3);
        PermuteMessageAndRoundSse41(ref row0, ref row1, ref row2, ref row3,
            ref message0, ref message1, ref message2, ref message3);
        PermuteMessageAndRoundSse41(ref row0, ref row1, ref row2, ref row3,
            ref message0, ref message1, ref message2, ref message3);
        PermuteMessageAndRoundSse41(ref row0, ref row1, ref row2, ref row3,
            ref message0, ref message1, ref message2, ref message3);
        PermuteMessageAndRoundSse41(ref row0, ref row1, ref row2, ref row3,
            ref message0, ref message1, ref message2, ref message3);
        PermuteMessageAndRoundSse41(ref row0, ref row1, ref row2, ref row3,
            ref message0, ref message1, ref message2, ref message3);

        outRow0 = row0;
        outRow1 = row1;
        outRow2 = row2;
        outRow3 = row3;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void PermuteMessageAndRoundSse41(
        ref Vector128<uint> row0,
        ref Vector128<uint> row1,
        ref Vector128<uint> row2,
        ref Vector128<uint> row3,
        ref Vector128<uint> message0,
        ref Vector128<uint> message1,
        ref Vector128<uint> message2,
        ref Vector128<uint> message3)
    {
        var permuted0 = Sse2.Shuffle(
            Sse.Shuffle(message0.AsSingle(), message1.AsSingle(), 0xD6).AsUInt32(),
            0x39);
        var permuted1 = Sse.Shuffle(message2.AsSingle(), message3.AsSingle(), 0xFA).AsUInt32();
        var temporary = Sse2.Shuffle(message0, 0x0F);
        permuted1 = Sse41.Blend(temporary.AsInt16(), permuted1.AsInt16(), 0xCC).AsUInt32();
        Mix(ref row0, ref row1, ref row2, ref row3, permuted0, permuted1);
        DiagonalizeSse41(ref row0, ref row2, ref row3);

        var permuted2 = Sse2.UnpackLow(message3.AsUInt64(), message1.AsUInt64()).AsUInt32();
        temporary = Sse41.Blend(permuted2.AsInt16(), message2.AsInt16(), 0xC0).AsUInt32();
        permuted2 = Sse2.Shuffle(temporary, 0x78);
        var permuted3 = Sse2.UnpackHigh(message1, message3);
        temporary = Sse2.UnpackLow(message2, permuted3);
        permuted3 = Sse2.Shuffle(temporary, 0x1E);
        Mix(ref row0, ref row1, ref row2, ref row3, permuted2, permuted3);
        UndiagonalizeSse41(ref row0, ref row2, ref row3);

        message0 = permuted0;
        message1 = permuted1;
        message2 = permuted2;
        message3 = permuted3;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void DiagonalizeSse41(
        ref Vector128<uint> row0,
        ref Vector128<uint> row2,
        ref Vector128<uint> row3)
    {
        row0 = Sse2.Shuffle(row0, 0x93);
        row3 = Sse2.Shuffle(row3, 0x4E);
        row2 = Sse2.Shuffle(row2, 0x39);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void UndiagonalizeSse41(
        ref Vector128<uint> row0,
        ref Vector128<uint> row2,
        ref Vector128<uint> row3)
    {
        row0 = Sse2.Shuffle(row0, 0x39);
        row3 = Sse2.Shuffle(row3, 0x4E);
        row2 = Sse2.Shuffle(row2, 0x93);
    }

    [InlineArray(4)]
    private struct Vector128x4
    {
        private Vector128<uint> _e0;
    }

    [InlineArray(8)]
    private struct Vector128x8
    {
        private Vector128<uint> _e0;
    }

    [InlineArray(16)]
    private struct Vector128x16
    {
        private Vector128<uint> _e0;
    }

    private static int TryHashMany4X86(
        ReadOnlySpan<byte> input,
        ReadOnlySpan<uint> keyWords,
        ulong chunkCounter,
        uint flags,
        Span<uint> output)
    {
        return Sse2.IsSupported && input.Length >= 4 * ChunkLength
            ? Hash4ChunksX86(input, keyWords, chunkCounter, flags, output)
            : 0;
    }

    private static int TryHashMany8X86(
        ReadOnlySpan<byte> input,
        ReadOnlySpan<uint> keyWords,
        ulong chunkCounter,
        uint flags,
        Span<uint> output)
    {
        if (!Sse2.IsSupported || input.Length < 8 * ChunkLength)
        {
            return 0;
        }

        Hash4ChunksX86(input, keyWords, chunkCounter, flags, output);
        Hash4ChunksX86(
            input[(4 * ChunkLength)..],
            keyWords,
            chunkCounter + 4,
            flags,
            output[(4 * 8)..]);
        return 8;
    }

    [SkipLocalsInit]
    internal static int Hash4ChunksX86(
        ReadOnlySpan<byte> input,
        ReadOnlySpan<uint> keyWords,
        ulong chunkCounter,
        uint flags,
        Span<uint> output)
    {
        const int Degree = 4;
        var inputWords = MemoryMarshal.Cast<byte, uint>(input[..(Degree * ChunkLength)]);
        Vector128x8 chainingValuesBuffer;
        Vector128x16 messageBuffer;
        Vector128x4 row3Buffer;
        Vector128x8 initBuffer;
        Unsafe.SkipInit(out chainingValuesBuffer);
        Unsafe.SkipInit(out messageBuffer);
        Unsafe.SkipInit(out row3Buffer);
        Unsafe.SkipInit(out initBuffer);
        ref var initWord = ref Unsafe.As<Vector128x8, Vector128<uint>>(ref initBuffer);
        InitBlockConstants4X86(ref initWord, chunkCounter);
        Hash4ChunksX86Core(
            ref MemoryMarshal.GetReference(inputWords),
            ref MemoryMarshal.GetReference(keyWords),
            flags,
            ref MemoryMarshal.GetReference(output),
            ref Unsafe.As<Vector128x8, Vector128<uint>>(ref chainingValuesBuffer),
            ref Unsafe.As<Vector128x16, Vector128<uint>>(ref messageBuffer),
            ref Unsafe.As<Vector128x4, Vector128<uint>>(ref row3Buffer),
            ref initWord);
        return Degree;
    }

    [SkipLocalsInit]
    internal static void HashMany4ChunksX86(
        ReadOnlySpan<byte> input,
        int chunkCount,
        ReadOnlySpan<uint> keyWords,
        ulong chunkCounter,
        uint flags,
        Span<uint> output)
    {
        var inputWords = MemoryMarshal.Cast<byte, uint>(input[..(chunkCount * ChunkLength)]);
        Vector128x8 chainingValuesBuffer;
        Vector128x16 messageBuffer;
        Vector128x4 row3Buffer;
        Vector128x8 initBuffer;
        Unsafe.SkipInit(out chainingValuesBuffer);
        Unsafe.SkipInit(out messageBuffer);
        Unsafe.SkipInit(out row3Buffer);
        Unsafe.SkipInit(out initBuffer);
        ref var initWord = ref Unsafe.As<Vector128x8, Vector128<uint>>(ref initBuffer);
        InitBlockConstants4X86(ref initWord, chunkCounter);
        HashMany4ChunksX86Core(
            ref MemoryMarshal.GetReference(inputWords),
            chunkCount,
            ref MemoryMarshal.GetReference(keyWords),
            flags,
            ref MemoryMarshal.GetReference(output),
            ref Unsafe.As<Vector128x8, Vector128<uint>>(ref chainingValuesBuffer),
            ref Unsafe.As<Vector128x16, Vector128<uint>>(ref messageBuffer),
            ref Unsafe.As<Vector128x4, Vector128<uint>>(ref row3Buffer),
            ref initWord);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void InitBlockConstants4X86(ref Vector128<uint> initWord, ulong chunkCounter)
    {
        initWord = Vector128.Create(0x6A09E667u);
        Unsafe.Add(ref initWord, 1) = Vector128.Create(0xBB67AE85u);
        Unsafe.Add(ref initWord, 2) = Vector128.Create(0x3C6EF372u);
        Unsafe.Add(ref initWord, 3) = Vector128.Create(0xA54FF53Au);
        Unsafe.Add(ref initWord, 4) = Vector128.Create((uint)chunkCounter) + Vector128.Create(0u, 1u, 2u, 3u);
        Unsafe.Add(ref initWord, 5) = CreateCounterHigh4(chunkCounter);
        Unsafe.Add(ref initWord, 6) = Vector128.Create((uint)BlockLength);
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void Hash4ChunksX86Core(
        ref uint inputWord,
        ref uint keyWord,
        uint flags,
        ref uint outputWord,
        ref Vector128<uint> chainingValue,
        ref Vector128<uint> messageWord,
        ref Vector128<uint> row3Word,
        ref Vector128<uint> initWord)
    {
        chainingValue = Vector128.Create(keyWord);
        Unsafe.Add(ref chainingValue, 1) = Vector128.Create(Unsafe.Add(ref keyWord, 1));
        Unsafe.Add(ref chainingValue, 2) = Vector128.Create(Unsafe.Add(ref keyWord, 2));
        Unsafe.Add(ref chainingValue, 3) = Vector128.Create(Unsafe.Add(ref keyWord, 3));
        Unsafe.Add(ref chainingValue, 4) = Vector128.Create(Unsafe.Add(ref keyWord, 4));
        Unsafe.Add(ref chainingValue, 5) = Vector128.Create(Unsafe.Add(ref keyWord, 5));
        Unsafe.Add(ref chainingValue, 6) = Vector128.Create(Unsafe.Add(ref keyWord, 6));
        Unsafe.Add(ref chainingValue, 7) = Vector128.Create(Unsafe.Add(ref keyWord, 7));

        for (var block = 0; block < ChunkLength / BlockLength; block++)
        {
            LoadAndTranspose4X86(ref inputWord, ref messageWord, 256);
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

            Compress4X86Core(ref chainingValue, ref messageWord, ref initWord, blockFlags, ref row3Word);
        }

        StoreTransposed4X86(ref chainingValue, ref outputWord, 4);
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void HashMany4ChunksX86Core(
        ref uint inputWord,
        int chunkCount,
        ref uint keyWord,
        uint flags,
        ref uint outputWord,
        ref Vector128<uint> chainingValue,
        ref Vector128<uint> messageWord,
        ref Vector128<uint> row3Word,
        ref Vector128<uint> initWord)
    {
        chainingValue = Vector128.Create(keyWord);
        Unsafe.Add(ref chainingValue, 1) = Vector128.Create(Unsafe.Add(ref keyWord, 1));
        Unsafe.Add(ref chainingValue, 2) = Vector128.Create(Unsafe.Add(ref keyWord, 2));
        Unsafe.Add(ref chainingValue, 3) = Vector128.Create(Unsafe.Add(ref keyWord, 3));
        Unsafe.Add(ref chainingValue, 4) = Vector128.Create(Unsafe.Add(ref keyWord, 4));
        Unsafe.Add(ref chainingValue, 5) = Vector128.Create(Unsafe.Add(ref keyWord, 5));
        Unsafe.Add(ref chainingValue, 6) = Vector128.Create(Unsafe.Add(ref keyWord, 6));
        Unsafe.Add(ref chainingValue, 7) = Vector128.Create(Unsafe.Add(ref keyWord, 7));

        nuint off1 = chunkCount > 1 ? 256u : 0u;
        nuint off2 = chunkCount > 2 ? 512u : 0u;
        nuint off3 = chunkCount > 3 ? 768u : 0u;

        for (var block = 0; block < ChunkLength / BlockLength; block++)
        {
            Transpose4StoreX86(
                Vector128.LoadUnsafe(ref inputWord), Vector128.LoadUnsafe(ref inputWord, off1),
                Vector128.LoadUnsafe(ref inputWord, off2), Vector128.LoadUnsafe(ref inputWord, off3),
                ref messageWord);
            Transpose4StoreX86(
                Vector128.LoadUnsafe(ref inputWord, 4), Vector128.LoadUnsafe(ref inputWord, off1 + 4),
                Vector128.LoadUnsafe(ref inputWord, off2 + 4), Vector128.LoadUnsafe(ref inputWord, off3 + 4),
                ref Unsafe.Add(ref messageWord, 4));
            Transpose4StoreX86(
                Vector128.LoadUnsafe(ref inputWord, 8), Vector128.LoadUnsafe(ref inputWord, off1 + 8),
                Vector128.LoadUnsafe(ref inputWord, off2 + 8), Vector128.LoadUnsafe(ref inputWord, off3 + 8),
                ref Unsafe.Add(ref messageWord, 8));
            Transpose4StoreX86(
                Vector128.LoadUnsafe(ref inputWord, 12), Vector128.LoadUnsafe(ref inputWord, off1 + 12),
                Vector128.LoadUnsafe(ref inputWord, off2 + 12), Vector128.LoadUnsafe(ref inputWord, off3 + 12),
                ref Unsafe.Add(ref messageWord, 12));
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

            Compress4X86Core(ref chainingValue, ref messageWord, ref initWord, blockFlags, ref row3Word);
        }

        StoreTransposed4X86(ref chainingValue, ref outputWord, chunkCount);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> CreateCounterHigh4(ulong chunkCounter)
    {
        if ((uint)chunkCounter <= uint.MaxValue - 3)
        {
            return Vector128.Create((uint)(chunkCounter >> 32));
        }

        return CreateCounterHigh4Overflow(chunkCounter);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Vector128<uint> CreateCounterHigh4Overflow(ulong chunkCounter) =>
        Vector128.Create(
            (uint)(chunkCounter >> 32), (uint)((chunkCounter + 1) >> 32),
            (uint)((chunkCounter + 2) >> 32), (uint)((chunkCounter + 3) >> 32));

    [SkipLocalsInit]
    private static bool TryCompress4ParentsX86(
        ReadOnlySpan<uint> childChainingValues,
        int parentCount,
        ReadOnlySpan<uint> keyWords,
        uint flags,
        Span<uint> output)
    {
        if (!Sse2.IsSupported || parentCount is < 1 or > 4)
        {
            return false;
        }

        Vector128x8 chainingValuesBuffer;
        Vector128x16 messageBuffer;
        Vector128x4 row3Buffer;
        Vector128x8 initBuffer;
        Unsafe.SkipInit(out chainingValuesBuffer);
        Unsafe.SkipInit(out messageBuffer);
        Unsafe.SkipInit(out row3Buffer);
        Unsafe.SkipInit(out initBuffer);
        ref var initWord = ref Unsafe.As<Vector128x8, Vector128<uint>>(ref initBuffer);
        initWord = Vector128.Create(0x6A09E667u);
        Unsafe.Add(ref initWord, 1) = Vector128.Create(0xBB67AE85u);
        Unsafe.Add(ref initWord, 2) = Vector128.Create(0x3C6EF372u);
        Unsafe.Add(ref initWord, 3) = Vector128.Create(0xA54FF53Au);
        Unsafe.Add(ref initWord, 4) = Vector128<uint>.Zero;
        Unsafe.Add(ref initWord, 5) = Vector128<uint>.Zero;
        Unsafe.Add(ref initWord, 6) = Vector128.Create((uint)BlockLength);
        Compress4ParentsX86Core(
            ref MemoryMarshal.GetReference(childChainingValues),
            parentCount,
            ref MemoryMarshal.GetReference(keyWords),
            flags,
            ref MemoryMarshal.GetReference(output),
            ref Unsafe.As<Vector128x8, Vector128<uint>>(ref chainingValuesBuffer),
            ref Unsafe.As<Vector128x16, Vector128<uint>>(ref messageBuffer),
            ref Unsafe.As<Vector128x4, Vector128<uint>>(ref row3Buffer),
            ref initWord);
        return true;
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void Compress4ParentsX86Core(
        ref uint childWord,
        int parentCount,
        ref uint keyWord,
        uint flags,
        ref uint outputWord,
        ref Vector128<uint> chainingValue,
        ref Vector128<uint> messageWord,
        ref Vector128<uint> row3Word,
        ref Vector128<uint> initWord)
    {
        chainingValue = Vector128.Create(keyWord);
        Unsafe.Add(ref chainingValue, 1) = Vector128.Create(Unsafe.Add(ref keyWord, 1));
        Unsafe.Add(ref chainingValue, 2) = Vector128.Create(Unsafe.Add(ref keyWord, 2));
        Unsafe.Add(ref chainingValue, 3) = Vector128.Create(Unsafe.Add(ref keyWord, 3));
        Unsafe.Add(ref chainingValue, 4) = Vector128.Create(Unsafe.Add(ref keyWord, 4));
        Unsafe.Add(ref chainingValue, 5) = Vector128.Create(Unsafe.Add(ref keyWord, 5));
        Unsafe.Add(ref chainingValue, 6) = Vector128.Create(Unsafe.Add(ref keyWord, 6));
        Unsafe.Add(ref chainingValue, 7) = Vector128.Create(Unsafe.Add(ref keyWord, 7));

        ref var p0 = ref childWord;
        ref var p1 = ref parentCount > 1 ? ref Unsafe.Add(ref childWord, 16) : ref childWord;
        ref var p2 = ref parentCount > 2 ? ref Unsafe.Add(ref childWord, 32) : ref childWord;
        ref var p3 = ref parentCount > 3 ? ref Unsafe.Add(ref childWord, 48) : ref childWord;

        Transpose4StoreX86(
            Vector128.LoadUnsafe(ref p0), Vector128.LoadUnsafe(ref p1),
            Vector128.LoadUnsafe(ref p2), Vector128.LoadUnsafe(ref p3),
            ref messageWord);
        Transpose4StoreX86(
            Vector128.LoadUnsafe(ref p0, 4), Vector128.LoadUnsafe(ref p1, 4),
            Vector128.LoadUnsafe(ref p2, 4), Vector128.LoadUnsafe(ref p3, 4),
            ref Unsafe.Add(ref messageWord, 4));
        Transpose4StoreX86(
            Vector128.LoadUnsafe(ref p0, 8), Vector128.LoadUnsafe(ref p1, 8),
            Vector128.LoadUnsafe(ref p2, 8), Vector128.LoadUnsafe(ref p3, 8),
            ref Unsafe.Add(ref messageWord, 8));
        Transpose4StoreX86(
            Vector128.LoadUnsafe(ref p0, 12), Vector128.LoadUnsafe(ref p1, 12),
            Vector128.LoadUnsafe(ref p2, 12), Vector128.LoadUnsafe(ref p3, 12),
            ref Unsafe.Add(ref messageWord, 12));

        Compress4X86Core(ref chainingValue, ref messageWord, ref initWord, flags | Parent, ref row3Word);
        StoreTransposed4X86(ref chainingValue, ref outputWord, parentCount);
    }

    private static bool TryCompressParentsX86(
        ReadOnlySpan<uint> childChainingValues,
        int parentCount,
        ReadOnlySpan<uint> keyWords,
        uint flags,
        Span<uint> output)
    {
        if (!Sse2.IsSupported || parentCount is < 1 or > 8)
        {
            return false;
        }

        var firstCount = Math.Min(parentCount, 4);
        TryCompress4ParentsX86(childChainingValues, firstCount, keyWords, flags, output);
        if (parentCount > 4)
        {
            TryCompress4ParentsX86(
                childChainingValues[(4 * 16)..],
                parentCount - 4,
                keyWords,
                flags,
                output[(4 * 8)..]);
        }

        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void LoadAndTranspose4X86(
        ref uint inputWord,
        ref Vector128<uint> messageWord,
        nuint laneStride)
    {
        ref var lane1 = ref Unsafe.Add(ref inputWord, laneStride);
        ref var lane2 = ref Unsafe.Add(ref inputWord, 2 * laneStride);
        ref var lane3 = ref Unsafe.Add(ref inputWord, 3 * laneStride);

        Transpose4StoreX86(
            Vector128.LoadUnsafe(ref inputWord), Vector128.LoadUnsafe(ref lane1),
            Vector128.LoadUnsafe(ref lane2), Vector128.LoadUnsafe(ref lane3),
            ref messageWord);
        Transpose4StoreX86(
            Vector128.LoadUnsafe(ref inputWord, 4), Vector128.LoadUnsafe(ref lane1, 4),
            Vector128.LoadUnsafe(ref lane2, 4), Vector128.LoadUnsafe(ref lane3, 4),
            ref Unsafe.Add(ref messageWord, 4));
        Transpose4StoreX86(
            Vector128.LoadUnsafe(ref inputWord, 8), Vector128.LoadUnsafe(ref lane1, 8),
            Vector128.LoadUnsafe(ref lane2, 8), Vector128.LoadUnsafe(ref lane3, 8),
            ref Unsafe.Add(ref messageWord, 8));
        Transpose4StoreX86(
            Vector128.LoadUnsafe(ref inputWord, 12), Vector128.LoadUnsafe(ref lane1, 12),
            Vector128.LoadUnsafe(ref lane2, 12), Vector128.LoadUnsafe(ref lane3, 12),
            ref Unsafe.Add(ref messageWord, 12));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Transpose4StoreX86(
        Vector128<uint> row0,
        Vector128<uint> row1,
        Vector128<uint> row2,
        Vector128<uint> row3,
        ref Vector128<uint> dst)
    {
        var row01Low = Sse2.UnpackLow(row0, row1);
        var row01High = Sse2.UnpackHigh(row0, row1);
        var row23Low = Sse2.UnpackLow(row2, row3);
        var row23High = Sse2.UnpackHigh(row2, row3);
        dst = Sse2.UnpackLow(row01Low.AsUInt64(), row23Low.AsUInt64()).AsUInt32();
        Unsafe.Add(ref dst, 1) = Sse2.UnpackHigh(row01Low.AsUInt64(), row23Low.AsUInt64()).AsUInt32();
        Unsafe.Add(ref dst, 2) = Sse2.UnpackLow(row01High.AsUInt64(), row23High.AsUInt64()).AsUInt32();
        Unsafe.Add(ref dst, 3) = Sse2.UnpackHigh(row01High.AsUInt64(), row23High.AsUInt64()).AsUInt32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StoreTransposed4X86(
        ref Vector128<uint> chainingValue,
        ref uint outputWord,
        int count)
    {
        var r0 = chainingValue;
        var r1 = Unsafe.Add(ref chainingValue, 1);
        var r2 = Unsafe.Add(ref chainingValue, 2);
        var r3 = Unsafe.Add(ref chainingValue, 3);
        var r4 = Unsafe.Add(ref chainingValue, 4);
        var r5 = Unsafe.Add(ref chainingValue, 5);
        var r6 = Unsafe.Add(ref chainingValue, 6);
        var r7 = Unsafe.Add(ref chainingValue, 7);
        var r01L = Sse2.UnpackLow(r0, r1);
        var r01H = Sse2.UnpackHigh(r0, r1);
        var r23L = Sse2.UnpackLow(r2, r3);
        var r23H = Sse2.UnpackHigh(r2, r3);
        var lo0 = Sse2.UnpackLow(r01L.AsUInt64(), r23L.AsUInt64()).AsUInt32();
        var lo1 = Sse2.UnpackHigh(r01L.AsUInt64(), r23L.AsUInt64()).AsUInt32();
        var lo2 = Sse2.UnpackLow(r01H.AsUInt64(), r23H.AsUInt64()).AsUInt32();
        var lo3 = Sse2.UnpackHigh(r01H.AsUInt64(), r23H.AsUInt64()).AsUInt32();

        var r45L = Sse2.UnpackLow(r4, r5);
        var r45H = Sse2.UnpackHigh(r4, r5);
        var r67L = Sse2.UnpackLow(r6, r7);
        var r67H = Sse2.UnpackHigh(r6, r7);
        var hi0 = Sse2.UnpackLow(r45L.AsUInt64(), r67L.AsUInt64()).AsUInt32();
        var hi1 = Sse2.UnpackHigh(r45L.AsUInt64(), r67L.AsUInt64()).AsUInt32();
        var hi2 = Sse2.UnpackLow(r45H.AsUInt64(), r67H.AsUInt64()).AsUInt32();
        var hi3 = Sse2.UnpackHigh(r45H.AsUInt64(), r67H.AsUInt64()).AsUInt32();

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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Compress4X86Core(
        ref Vector128<uint> chainingValue,
        ref Vector128<uint> message,
        ref Vector128<uint> initWord,
        uint flags,
        ref Vector128<uint> row3)
    {
        var v0 = chainingValue;
        var v1 = Unsafe.Add(ref chainingValue, 1);
        var v2 = Unsafe.Add(ref chainingValue, 2);
        var v3 = Unsafe.Add(ref chainingValue, 3);
        var v4 = Unsafe.Add(ref chainingValue, 4);
        var v5 = Unsafe.Add(ref chainingValue, 5);
        var v6 = Unsafe.Add(ref chainingValue, 6);
        var v7 = Unsafe.Add(ref chainingValue, 7);
        var v8 = initWord;
        var v9 = Unsafe.Add(ref initWord, 1);
        var v10 = Unsafe.Add(ref initWord, 2);
        var v11 = Unsafe.Add(ref initWord, 3);

        // Keep row 3 (v12..v15) in caller-provided memory on 16-register SSE/AVX targets so
        // v0..v11, temporaries, and shuffle masks remain in XMM registers without spilling.
        ref var v12 = ref row3;
        ref var v13 = ref Unsafe.Add(ref row3, 1);
        ref var v14 = ref Unsafe.Add(ref row3, 2);
        ref var v15 = ref Unsafe.Add(ref row3, 3);
        v12 = Unsafe.Add(ref initWord, 4);
        v13 = Unsafe.Add(ref initWord, 5);
        v14 = Unsafe.Add(ref initWord, 6);
        v15 = Vector128.Create(flags);

        Mix4X86(ref v0, ref v4, ref v8, ref v12, ref message, 0, 1);
        Mix4X86(ref v1, ref v5, ref v9, ref v13, ref message, 2, 3);
        Mix4X86(ref v2, ref v6, ref v10, ref v14, ref message, 4, 5);
        Mix4X86(ref v3, ref v7, ref v11, ref v15, ref message, 6, 7);
        Mix4X86(ref v0, ref v5, ref v10, ref v15, ref message, 8, 9);
        Mix4X86(ref v1, ref v6, ref v11, ref v12, ref message, 10, 11);
        Mix4X86(ref v2, ref v7, ref v8, ref v13, ref message, 12, 13);
        Mix4X86(ref v3, ref v4, ref v9, ref v14, ref message, 14, 15);

        Mix4X86(ref v0, ref v4, ref v8, ref v12, ref message, 2, 6);
        Mix4X86(ref v1, ref v5, ref v9, ref v13, ref message, 3, 10);
        Mix4X86(ref v2, ref v6, ref v10, ref v14, ref message, 7, 0);
        Mix4X86(ref v3, ref v7, ref v11, ref v15, ref message, 4, 13);
        Mix4X86(ref v0, ref v5, ref v10, ref v15, ref message, 1, 11);
        Mix4X86(ref v1, ref v6, ref v11, ref v12, ref message, 12, 5);
        Mix4X86(ref v2, ref v7, ref v8, ref v13, ref message, 9, 14);
        Mix4X86(ref v3, ref v4, ref v9, ref v14, ref message, 15, 8);

        Mix4X86(ref v0, ref v4, ref v8, ref v12, ref message, 3, 4);
        Mix4X86(ref v1, ref v5, ref v9, ref v13, ref message, 10, 12);
        Mix4X86(ref v2, ref v6, ref v10, ref v14, ref message, 13, 2);
        Mix4X86(ref v3, ref v7, ref v11, ref v15, ref message, 7, 14);
        Mix4X86(ref v0, ref v5, ref v10, ref v15, ref message, 6, 5);
        Mix4X86(ref v1, ref v6, ref v11, ref v12, ref message, 9, 0);
        Mix4X86(ref v2, ref v7, ref v8, ref v13, ref message, 11, 15);
        Mix4X86(ref v3, ref v4, ref v9, ref v14, ref message, 8, 1);

        Mix4X86(ref v0, ref v4, ref v8, ref v12, ref message, 10, 7);
        Mix4X86(ref v1, ref v5, ref v9, ref v13, ref message, 12, 9);
        Mix4X86(ref v2, ref v6, ref v10, ref v14, ref message, 14, 3);
        Mix4X86(ref v3, ref v7, ref v11, ref v15, ref message, 13, 15);
        Mix4X86(ref v0, ref v5, ref v10, ref v15, ref message, 4, 0);
        Mix4X86(ref v1, ref v6, ref v11, ref v12, ref message, 11, 2);
        Mix4X86(ref v2, ref v7, ref v8, ref v13, ref message, 5, 8);
        Mix4X86(ref v3, ref v4, ref v9, ref v14, ref message, 1, 6);

        Mix4X86(ref v0, ref v4, ref v8, ref v12, ref message, 12, 13);
        Mix4X86(ref v1, ref v5, ref v9, ref v13, ref message, 9, 11);
        Mix4X86(ref v2, ref v6, ref v10, ref v14, ref message, 15, 10);
        Mix4X86(ref v3, ref v7, ref v11, ref v15, ref message, 14, 8);
        Mix4X86(ref v0, ref v5, ref v10, ref v15, ref message, 7, 2);
        Mix4X86(ref v1, ref v6, ref v11, ref v12, ref message, 5, 3);
        Mix4X86(ref v2, ref v7, ref v8, ref v13, ref message, 0, 1);
        Mix4X86(ref v3, ref v4, ref v9, ref v14, ref message, 6, 4);

        Mix4X86(ref v0, ref v4, ref v8, ref v12, ref message, 9, 14);
        Mix4X86(ref v1, ref v5, ref v9, ref v13, ref message, 11, 5);
        Mix4X86(ref v2, ref v6, ref v10, ref v14, ref message, 8, 12);
        Mix4X86(ref v3, ref v7, ref v11, ref v15, ref message, 15, 1);
        Mix4X86(ref v0, ref v5, ref v10, ref v15, ref message, 13, 3);
        Mix4X86(ref v1, ref v6, ref v11, ref v12, ref message, 0, 10);
        Mix4X86(ref v2, ref v7, ref v8, ref v13, ref message, 2, 6);
        Mix4X86(ref v3, ref v4, ref v9, ref v14, ref message, 4, 7);

        Mix4X86(ref v0, ref v4, ref v8, ref v12, ref message, 11, 15);
        Mix4X86(ref v1, ref v5, ref v9, ref v13, ref message, 5, 0);
        Mix4X86(ref v2, ref v6, ref v10, ref v14, ref message, 1, 9);
        Mix4X86(ref v3, ref v7, ref v11, ref v15, ref message, 8, 6);
        Mix4X86(ref v0, ref v5, ref v10, ref v15, ref message, 14, 10);
        Mix4X86(ref v1, ref v6, ref v11, ref v12, ref message, 2, 12);
        Mix4X86(ref v2, ref v7, ref v8, ref v13, ref message, 3, 4);
        Mix4X86(ref v3, ref v4, ref v9, ref v14, ref message, 7, 13);

        chainingValue = v0 ^ v8;
        Unsafe.Add(ref chainingValue, 1) = v1 ^ v9;
        Unsafe.Add(ref chainingValue, 2) = v2 ^ v10;
        Unsafe.Add(ref chainingValue, 3) = v3 ^ v11;
        Unsafe.Add(ref chainingValue, 4) = v4 ^ v12;
        Unsafe.Add(ref chainingValue, 5) = v5 ^ v13;
        Unsafe.Add(ref chainingValue, 6) = v6 ^ v14;
        Unsafe.Add(ref chainingValue, 7) = v7 ^ v15;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Mix4X86(
        ref Vector128<uint> a,
        ref Vector128<uint> b,
        ref Vector128<uint> c,
        ref Vector128<uint> d,
        ref Vector128<uint> message,
        int messageX,
        int messageY)
    {
        a += Unsafe.Add(ref message, messageX);
        a += b;
        var dValue = RotateRight16X86(d ^ a);
        c += dValue;
        b = RotateRight12X86(b ^ c);
        a += Unsafe.Add(ref message, messageY);
        a += b;
        dValue = RotateRight8X86(dValue ^ a);
        d = dValue;
        c += dValue;
        b = RotateRight7X86(b ^ c);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> RotateRight16X86(Vector128<uint> value) =>
        Avx512F.VL.IsSupported
            ? Avx512F.VL.RotateRight(value, 16)
            : Ssse3.IsSupported
                ? Ssse3.Shuffle(value.AsByte(), RotateRight16Mask128).AsUInt32()
                : Sse2.ShuffleHigh(Sse2.ShuffleLow(value.AsUInt16(), 0xB1), 0xB1).AsUInt32();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> RotateRight12X86(Vector128<uint> value) =>
        Avx512F.VL.IsSupported
            ? Avx512F.VL.RotateRight(value, 12)
            : Sse2.Or(Sse2.ShiftRightLogical(value, 12), Sse2.ShiftLeftLogical(value, 20));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> RotateRight8X86(Vector128<uint> value) =>
        Avx512F.VL.IsSupported
            ? Avx512F.VL.RotateRight(value, 8)
            : Ssse3.IsSupported
                ? Ssse3.Shuffle(value.AsByte(), RotateRight8Mask128).AsUInt32()
                : Sse2.Or(Sse2.ShiftRightLogical(value, 8), Sse2.ShiftLeftLogical(value, 24));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> RotateRight7X86(Vector128<uint> value) =>
        Avx512F.VL.IsSupported
            ? Avx512F.VL.RotateRight(value, 7)
            : Sse2.Or(Sse2.ShiftRightLogical(value, 7), Sse2.ShiftLeftLogical(value, 25));
}
