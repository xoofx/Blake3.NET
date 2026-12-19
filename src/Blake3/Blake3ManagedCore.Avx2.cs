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
    [InlineArray(4)]
    private struct Vector256x4
    {
        private Vector256<uint> _e0;
    }

    [InlineArray(8)]
    private struct Vector256x8
    {
        private Vector256<uint> _e0;
    }

    [InlineArray(16)]
    private struct Vector256x16
    {
        private Vector256<uint> _e0;
    }

    [SkipLocalsInit]
    internal static int Hash8ChunksAvx2(
        ReadOnlySpan<byte> input,
        ReadOnlySpan<uint> keyWords,
        ulong chunkCounter,
        uint flags,
        Span<uint> output)
    {
        const int Degree = 8;
        var inputWords = MemoryMarshal.Cast<byte, uint>(input[..(Degree * ChunkLength)]);
        if (Avx512F.VL.IsSupported)
        {
            Hash8ChunksAvx512VLCore(
                ref MemoryMarshal.GetReference(inputWords),
                ref MemoryMarshal.GetReference(keyWords),
                chunkCounter,
                flags,
                ref MemoryMarshal.GetReference(output));
            return Degree;
        }

        Vector256x8 chainingValuesBuffer;
        Vector256x16 messageBuffer;
        Vector256x4 row3Buffer;
        Unsafe.SkipInit(out chainingValuesBuffer);
        Unsafe.SkipInit(out messageBuffer);
        Unsafe.SkipInit(out row3Buffer);
        Hash8ChunksAvx2Core(
            ref MemoryMarshal.GetReference(inputWords),
            ref MemoryMarshal.GetReference(keyWords),
            chunkCounter,
            flags,
            ref MemoryMarshal.GetReference(output),
            ref Unsafe.As<Vector256x8, Vector256<uint>>(ref chainingValuesBuffer),
            ref Unsafe.As<Vector256x16, Vector256<uint>>(ref messageBuffer),
            ref Unsafe.As<Vector256x4, Vector256<uint>>(ref row3Buffer));
        return Degree;
    }

    [SkipLocalsInit]
    internal static void HashMany8ChunksAvx2(
        ReadOnlySpan<byte> input,
        int chunkCount,
        ReadOnlySpan<uint> keyWords,
        ulong chunkCounter,
        uint flags,
        Span<uint> output)
    {
        var inputWords = MemoryMarshal.Cast<byte, uint>(input[..(chunkCount * ChunkLength)]);
        if (Avx512F.VL.IsSupported)
        {
            HashMany8ChunksAvx512VLCore(
                ref MemoryMarshal.GetReference(inputWords),
                chunkCount,
                ref MemoryMarshal.GetReference(keyWords),
                chunkCounter,
                flags,
                ref MemoryMarshal.GetReference(output));
            return;
        }

        Vector256x8 chainingValuesBuffer;
        Vector256x16 messageBuffer;
        Vector256x4 row3Buffer;
        Unsafe.SkipInit(out chainingValuesBuffer);
        Unsafe.SkipInit(out messageBuffer);
        Unsafe.SkipInit(out row3Buffer);
        HashMany8ChunksAvx2Core(
            ref MemoryMarshal.GetReference(inputWords),
            chunkCount,
            ref MemoryMarshal.GetReference(keyWords),
            chunkCounter,
            flags,
            ref MemoryMarshal.GetReference(output),
            ref Unsafe.As<Vector256x8, Vector256<uint>>(ref chainingValuesBuffer),
            ref Unsafe.As<Vector256x16, Vector256<uint>>(ref messageBuffer),
            ref Unsafe.As<Vector256x4, Vector256<uint>>(ref row3Buffer));
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void Hash8ChunksAvx512VLCore(
        ref uint inputWord,
        ref uint keyWord,
        ulong chunkCounter,
        uint flags,
        ref uint outputWord)
    {
        var counterLow = Vector256.Create((uint)chunkCounter) +
            Vector256.Create(0u, 1u, 2u, 3u, 4u, 5u, 6u, 7u);
        var counterHigh = CreateCounterHigh8(chunkCounter);

        var cv0 = Vector256.Create(keyWord);
        var cv1 = Vector256.Create(Unsafe.Add(ref keyWord, 1));
        var cv2 = Vector256.Create(Unsafe.Add(ref keyWord, 2));
        var cv3 = Vector256.Create(Unsafe.Add(ref keyWord, 3));
        var cv4 = Vector256.Create(Unsafe.Add(ref keyWord, 4));
        var cv5 = Vector256.Create(Unsafe.Add(ref keyWord, 5));
        var cv6 = Vector256.Create(Unsafe.Add(ref keyWord, 6));
        var cv7 = Vector256.Create(Unsafe.Add(ref keyWord, 7));

        for (var block = 0; block < ChunkLength / BlockLength; block++)
        {
            Transpose8Registers(
                Vector256.LoadUnsafe(ref inputWord),
                Vector256.LoadUnsafe(ref inputWord, 256),
                Vector256.LoadUnsafe(ref inputWord, 512),
                Vector256.LoadUnsafe(ref inputWord, 768),
                Vector256.LoadUnsafe(ref inputWord, 1024),
                Vector256.LoadUnsafe(ref inputWord, 1280),
                Vector256.LoadUnsafe(ref inputWord, 1536),
                Vector256.LoadUnsafe(ref inputWord, 1792),
                out var m0, out var m1, out var m2, out var m3,
                out var m4, out var m5, out var m6, out var m7);
            Transpose8Registers(
                Vector256.LoadUnsafe(ref inputWord, 8),
                Vector256.LoadUnsafe(ref inputWord, 256 + 8),
                Vector256.LoadUnsafe(ref inputWord, 512 + 8),
                Vector256.LoadUnsafe(ref inputWord, 768 + 8),
                Vector256.LoadUnsafe(ref inputWord, 1024 + 8),
                Vector256.LoadUnsafe(ref inputWord, 1280 + 8),
                Vector256.LoadUnsafe(ref inputWord, 1536 + 8),
                Vector256.LoadUnsafe(ref inputWord, 1792 + 8),
                out var m8, out var m9, out var m10, out var m11,
                out var m12, out var m13, out var m14, out var m15);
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

            Compress8Avx512VLRegisters(
                ref cv0, ref cv1, ref cv2, ref cv3, ref cv4, ref cv5, ref cv6, ref cv7,
                m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15,
                counterLow, counterHigh, blockFlags);
        }

        StoreTransposed8Registers(cv0, cv1, cv2, cv3, cv4, cv5, cv6, cv7, ref outputWord, 8);
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void HashMany8ChunksAvx512VLCore(
        ref uint inputWord,
        int chunkCount,
        ref uint keyWord,
        ulong chunkCounter,
        uint flags,
        ref uint outputWord)
    {
        var counterLow = Vector256.Create((uint)chunkCounter) +
            Vector256.Create(0u, 1u, 2u, 3u, 4u, 5u, 6u, 7u);
        var counterHigh = CreateCounterHigh8(chunkCounter);

        var cv0 = Vector256.Create(keyWord);
        var cv1 = Vector256.Create(Unsafe.Add(ref keyWord, 1));
        var cv2 = Vector256.Create(Unsafe.Add(ref keyWord, 2));
        var cv3 = Vector256.Create(Unsafe.Add(ref keyWord, 3));
        var cv4 = Vector256.Create(Unsafe.Add(ref keyWord, 4));
        var cv5 = Vector256.Create(Unsafe.Add(ref keyWord, 5));
        var cv6 = Vector256.Create(Unsafe.Add(ref keyWord, 6));
        var cv7 = Vector256.Create(Unsafe.Add(ref keyWord, 7));

        nuint off1 = chunkCount > 1 ? 256u : 0u;
        nuint off2 = chunkCount > 2 ? 512u : 0u;
        nuint off3 = chunkCount > 3 ? 768u : 0u;
        nuint off4 = chunkCount > 4 ? 1024u : 0u;
        nuint off5 = chunkCount > 5 ? 1280u : 0u;
        nuint off6 = chunkCount > 6 ? 1536u : 0u;
        nuint off7 = chunkCount > 7 ? 1792u : 0u;

        for (var block = 0; block < ChunkLength / BlockLength; block++)
        {
            Transpose8Registers(
                Vector256.LoadUnsafe(ref inputWord),
                Vector256.LoadUnsafe(ref inputWord, off1),
                Vector256.LoadUnsafe(ref inputWord, off2),
                Vector256.LoadUnsafe(ref inputWord, off3),
                Vector256.LoadUnsafe(ref inputWord, off4),
                Vector256.LoadUnsafe(ref inputWord, off5),
                Vector256.LoadUnsafe(ref inputWord, off6),
                Vector256.LoadUnsafe(ref inputWord, off7),
                out var m0, out var m1, out var m2, out var m3,
                out var m4, out var m5, out var m6, out var m7);
            Transpose8Registers(
                Vector256.LoadUnsafe(ref inputWord, 8),
                Vector256.LoadUnsafe(ref inputWord, off1 + 8),
                Vector256.LoadUnsafe(ref inputWord, off2 + 8),
                Vector256.LoadUnsafe(ref inputWord, off3 + 8),
                Vector256.LoadUnsafe(ref inputWord, off4 + 8),
                Vector256.LoadUnsafe(ref inputWord, off5 + 8),
                Vector256.LoadUnsafe(ref inputWord, off6 + 8),
                Vector256.LoadUnsafe(ref inputWord, off7 + 8),
                out var m8, out var m9, out var m10, out var m11,
                out var m12, out var m13, out var m14, out var m15);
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

            Compress8Avx512VLRegisters(
                ref cv0, ref cv1, ref cv2, ref cv3, ref cv4, ref cv5, ref cv6, ref cv7,
                m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15,
                counterLow, counterHigh, blockFlags);
        }

        StoreTransposed8Registers(cv0, cv1, cv2, cv3, cv4, cv5, cv6, cv7, ref outputWord, chunkCount);
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void Hash8ChunksAvx2Core(
        ref uint inputWord,
        ref uint keyWord,
        ulong chunkCounter,
        uint flags,
        ref uint outputWord,
        ref Vector256<uint> chainingValue,
        ref Vector256<uint> messageWord,
        ref Vector256<uint> row3Word)
    {
        chainingValue = Vector256.Create(keyWord);
        Unsafe.Add(ref chainingValue, 1) = Vector256.Create(Unsafe.Add(ref keyWord, 1));
        Unsafe.Add(ref chainingValue, 2) = Vector256.Create(Unsafe.Add(ref keyWord, 2));
        Unsafe.Add(ref chainingValue, 3) = Vector256.Create(Unsafe.Add(ref keyWord, 3));
        Unsafe.Add(ref chainingValue, 4) = Vector256.Create(Unsafe.Add(ref keyWord, 4));
        Unsafe.Add(ref chainingValue, 5) = Vector256.Create(Unsafe.Add(ref keyWord, 5));
        Unsafe.Add(ref chainingValue, 6) = Vector256.Create(Unsafe.Add(ref keyWord, 6));
        Unsafe.Add(ref chainingValue, 7) = Vector256.Create(Unsafe.Add(ref keyWord, 7));

        var counterLow = Vector256.Create((uint)chunkCounter) +
            Vector256.Create(0u, 1u, 2u, 3u, 4u, 5u, 6u, 7u);
        var counterHigh = CreateCounterHigh8(chunkCounter);

        for (var block = 0; block < ChunkLength / BlockLength; block++)
        {
            LoadAndTranspose8(ref inputWord, ref messageWord);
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

            Compress8Avx2Core(ref chainingValue, ref messageWord, counterLow, counterHigh, blockFlags, ref row3Word);
        }

        StoreTransposed8(ref chainingValue, ref outputWord, 8);
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void HashMany8ChunksAvx2Core(
        ref uint inputWord,
        int chunkCount,
        ref uint keyWord,
        ulong chunkCounter,
        uint flags,
        ref uint outputWord,
        ref Vector256<uint> chainingValue,
        ref Vector256<uint> messageWord,
        ref Vector256<uint> row3Word)
    {
        chainingValue = Vector256.Create(keyWord);
        Unsafe.Add(ref chainingValue, 1) = Vector256.Create(Unsafe.Add(ref keyWord, 1));
        Unsafe.Add(ref chainingValue, 2) = Vector256.Create(Unsafe.Add(ref keyWord, 2));
        Unsafe.Add(ref chainingValue, 3) = Vector256.Create(Unsafe.Add(ref keyWord, 3));
        Unsafe.Add(ref chainingValue, 4) = Vector256.Create(Unsafe.Add(ref keyWord, 4));
        Unsafe.Add(ref chainingValue, 5) = Vector256.Create(Unsafe.Add(ref keyWord, 5));
        Unsafe.Add(ref chainingValue, 6) = Vector256.Create(Unsafe.Add(ref keyWord, 6));
        Unsafe.Add(ref chainingValue, 7) = Vector256.Create(Unsafe.Add(ref keyWord, 7));

        var counterLow = Vector256.Create((uint)chunkCounter) +
            Vector256.Create(0u, 1u, 2u, 3u, 4u, 5u, 6u, 7u);
        var counterHigh = CreateCounterHigh8(chunkCounter);

        nuint off1 = chunkCount > 1 ? 256u : 0u;
        nuint off2 = chunkCount > 2 ? 512u : 0u;
        nuint off3 = chunkCount > 3 ? 768u : 0u;
        nuint off4 = chunkCount > 4 ? 1024u : 0u;
        nuint off5 = chunkCount > 5 ? 1280u : 0u;
        nuint off6 = chunkCount > 6 ? 1536u : 0u;
        nuint off7 = chunkCount > 7 ? 1792u : 0u;

        for (var block = 0; block < ChunkLength / BlockLength; block++)
        {
            Transpose8Store(
                Vector256.LoadUnsafe(ref inputWord),
                Vector256.LoadUnsafe(ref inputWord, off1),
                Vector256.LoadUnsafe(ref inputWord, off2),
                Vector256.LoadUnsafe(ref inputWord, off3),
                Vector256.LoadUnsafe(ref inputWord, off4),
                Vector256.LoadUnsafe(ref inputWord, off5),
                Vector256.LoadUnsafe(ref inputWord, off6),
                Vector256.LoadUnsafe(ref inputWord, off7),
                ref messageWord);
            Transpose8Store(
                Vector256.LoadUnsafe(ref inputWord, 8),
                Vector256.LoadUnsafe(ref inputWord, off1 + 8),
                Vector256.LoadUnsafe(ref inputWord, off2 + 8),
                Vector256.LoadUnsafe(ref inputWord, off3 + 8),
                Vector256.LoadUnsafe(ref inputWord, off4 + 8),
                Vector256.LoadUnsafe(ref inputWord, off5 + 8),
                Vector256.LoadUnsafe(ref inputWord, off6 + 8),
                Vector256.LoadUnsafe(ref inputWord, off7 + 8),
                ref Unsafe.Add(ref messageWord, 8));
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

            Compress8Avx2Core(ref chainingValue, ref messageWord, counterLow, counterHigh, blockFlags, ref row3Word);
        }

        StoreTransposed8(ref chainingValue, ref outputWord, chunkCount);
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static bool TryCompress8Parents(
        ReadOnlySpan<uint> childChainingValues,
        int parentCount,
        ReadOnlySpan<uint> keyWords,
        uint flags,
        Span<uint> output)
    {
        if (!Avx2.IsSupported || parentCount is < 1 or > 8)
        {
            return false;
        }

        ref var childWord = ref MemoryMarshal.GetReference(childChainingValues);
        ref var keyWord = ref MemoryMarshal.GetReference(keyWords);
        ref var outputWord = ref MemoryMarshal.GetReference(output);

        if (Avx512F.VL.IsSupported)
        {
            var cv0 = Vector256.Create(keyWord);
            var cv1 = Vector256.Create(Unsafe.Add(ref keyWord, 1));
            var cv2 = Vector256.Create(Unsafe.Add(ref keyWord, 2));
            var cv3 = Vector256.Create(Unsafe.Add(ref keyWord, 3));
            var cv4 = Vector256.Create(Unsafe.Add(ref keyWord, 4));
            var cv5 = Vector256.Create(Unsafe.Add(ref keyWord, 5));
            var cv6 = Vector256.Create(Unsafe.Add(ref keyWord, 6));
            var cv7 = Vector256.Create(Unsafe.Add(ref keyWord, 7));

            ref var p0 = ref childWord;
            ref var p1 = ref parentCount > 1 ? ref Unsafe.Add(ref childWord, 16) : ref childWord;
            ref var p2 = ref parentCount > 2 ? ref Unsafe.Add(ref childWord, 32) : ref childWord;
            ref var p3 = ref parentCount > 3 ? ref Unsafe.Add(ref childWord, 48) : ref childWord;
            ref var p4 = ref parentCount > 4 ? ref Unsafe.Add(ref childWord, 64) : ref childWord;
            ref var p5 = ref parentCount > 5 ? ref Unsafe.Add(ref childWord, 80) : ref childWord;
            ref var p6 = ref parentCount > 6 ? ref Unsafe.Add(ref childWord, 96) : ref childWord;
            ref var p7 = ref parentCount > 7 ? ref Unsafe.Add(ref childWord, 112) : ref childWord;

            Transpose8Registers(
                Vector256.LoadUnsafe(ref p0), Vector256.LoadUnsafe(ref p1),
                Vector256.LoadUnsafe(ref p2), Vector256.LoadUnsafe(ref p3),
                Vector256.LoadUnsafe(ref p4), Vector256.LoadUnsafe(ref p5),
                Vector256.LoadUnsafe(ref p6), Vector256.LoadUnsafe(ref p7),
                out var m0, out var m1, out var m2, out var m3,
                out var m4, out var m5, out var m6, out var m7);
            Transpose8Registers(
                Vector256.LoadUnsafe(ref p0, 8), Vector256.LoadUnsafe(ref p1, 8),
                Vector256.LoadUnsafe(ref p2, 8), Vector256.LoadUnsafe(ref p3, 8),
                Vector256.LoadUnsafe(ref p4, 8), Vector256.LoadUnsafe(ref p5, 8),
                Vector256.LoadUnsafe(ref p6, 8), Vector256.LoadUnsafe(ref p7, 8),
                out var m8, out var m9, out var m10, out var m11,
                out var m12, out var m13, out var m14, out var m15);

            var zero = Vector256<uint>.Zero;
            Compress8Avx512VLRegisters(
                ref cv0, ref cv1, ref cv2, ref cv3, ref cv4, ref cv5, ref cv6, ref cv7,
                m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15,
                zero, zero, flags | Parent);
            StoreTransposed8Registers(cv0, cv1, cv2, cv3, cv4, cv5, cv6, cv7, ref outputWord, parentCount);
            return true;
        }

        Vector256x8 chainingValuesBuffer;
        Vector256x16 messageBuffer;
        Vector256x4 row3Buffer;
        Unsafe.SkipInit(out chainingValuesBuffer);
        Unsafe.SkipInit(out messageBuffer);
        Unsafe.SkipInit(out row3Buffer);
        Compress8ParentsAvx2Core(
            ref childWord,
            parentCount,
            ref keyWord,
            flags,
            ref outputWord,
            ref Unsafe.As<Vector256x8, Vector256<uint>>(ref chainingValuesBuffer),
            ref Unsafe.As<Vector256x16, Vector256<uint>>(ref messageBuffer),
            ref Unsafe.As<Vector256x4, Vector256<uint>>(ref row3Buffer));
        return true;
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void Compress8ParentsAvx2Core(
        ref uint childWord,
        int parentCount,
        ref uint keyWord,
        uint flags,
        ref uint outputWord,
        ref Vector256<uint> chainingValue,
        ref Vector256<uint> messageWord,
        ref Vector256<uint> row3Word)
    {
        chainingValue = Vector256.Create(keyWord);
        Unsafe.Add(ref chainingValue, 1) = Vector256.Create(Unsafe.Add(ref keyWord, 1));
        Unsafe.Add(ref chainingValue, 2) = Vector256.Create(Unsafe.Add(ref keyWord, 2));
        Unsafe.Add(ref chainingValue, 3) = Vector256.Create(Unsafe.Add(ref keyWord, 3));
        Unsafe.Add(ref chainingValue, 4) = Vector256.Create(Unsafe.Add(ref keyWord, 4));
        Unsafe.Add(ref chainingValue, 5) = Vector256.Create(Unsafe.Add(ref keyWord, 5));
        Unsafe.Add(ref chainingValue, 6) = Vector256.Create(Unsafe.Add(ref keyWord, 6));
        Unsafe.Add(ref chainingValue, 7) = Vector256.Create(Unsafe.Add(ref keyWord, 7));

        ref var p0 = ref childWord;
        ref var p1 = ref parentCount > 1 ? ref Unsafe.Add(ref childWord, 16) : ref childWord;
        ref var p2 = ref parentCount > 2 ? ref Unsafe.Add(ref childWord, 32) : ref childWord;
        ref var p3 = ref parentCount > 3 ? ref Unsafe.Add(ref childWord, 48) : ref childWord;
        ref var p4 = ref parentCount > 4 ? ref Unsafe.Add(ref childWord, 64) : ref childWord;
        ref var p5 = ref parentCount > 5 ? ref Unsafe.Add(ref childWord, 80) : ref childWord;
        ref var p6 = ref parentCount > 6 ? ref Unsafe.Add(ref childWord, 96) : ref childWord;
        ref var p7 = ref parentCount > 7 ? ref Unsafe.Add(ref childWord, 112) : ref childWord;

        Transpose8Store(
            Vector256.LoadUnsafe(ref p0), Vector256.LoadUnsafe(ref p1),
            Vector256.LoadUnsafe(ref p2), Vector256.LoadUnsafe(ref p3),
            Vector256.LoadUnsafe(ref p4), Vector256.LoadUnsafe(ref p5),
            Vector256.LoadUnsafe(ref p6), Vector256.LoadUnsafe(ref p7),
            ref messageWord);
        Transpose8Store(
            Vector256.LoadUnsafe(ref p0, 8), Vector256.LoadUnsafe(ref p1, 8),
            Vector256.LoadUnsafe(ref p2, 8), Vector256.LoadUnsafe(ref p3, 8),
            Vector256.LoadUnsafe(ref p4, 8), Vector256.LoadUnsafe(ref p5, 8),
            Vector256.LoadUnsafe(ref p6, 8), Vector256.LoadUnsafe(ref p7, 8),
            ref Unsafe.Add(ref messageWord, 8));

        var zero = Vector256<uint>.Zero;
        Compress8Avx2Core(ref chainingValue, ref messageWord, zero, zero, flags | Parent, ref row3Word);
        StoreTransposed8(ref chainingValue, ref outputWord, parentCount);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<uint> CreateCounterHigh8(ulong chunkCounter)
    {
        if ((uint)chunkCounter <= uint.MaxValue - 7)
        {
            return Vector256.Create((uint)(chunkCounter >> 32));
        }

        return CreateCounterHigh8Overflow(chunkCounter);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Vector256<uint> CreateCounterHigh8Overflow(ulong chunkCounter) =>
        Vector256.Create(
            (uint)(chunkCounter >> 32), (uint)((chunkCounter + 1) >> 32),
            (uint)((chunkCounter + 2) >> 32), (uint)((chunkCounter + 3) >> 32),
            (uint)((chunkCounter + 4) >> 32), (uint)((chunkCounter + 5) >> 32),
            (uint)((chunkCounter + 6) >> 32), (uint)((chunkCounter + 7) >> 32));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void LoadAndTranspose8(
        ref uint inputWord,
        ref Vector256<uint> messageWord)
    {
        Transpose8Store(
            Vector256.LoadUnsafe(ref inputWord),
            Vector256.LoadUnsafe(ref inputWord, 256),
            Vector256.LoadUnsafe(ref inputWord, 512),
            Vector256.LoadUnsafe(ref inputWord, 768),
            Vector256.LoadUnsafe(ref inputWord, 1024),
            Vector256.LoadUnsafe(ref inputWord, 1280),
            Vector256.LoadUnsafe(ref inputWord, 1536),
            Vector256.LoadUnsafe(ref inputWord, 1792),
            ref messageWord);
        Transpose8Store(
            Vector256.LoadUnsafe(ref inputWord, 8),
            Vector256.LoadUnsafe(ref inputWord, 256 + 8),
            Vector256.LoadUnsafe(ref inputWord, 512 + 8),
            Vector256.LoadUnsafe(ref inputWord, 768 + 8),
            Vector256.LoadUnsafe(ref inputWord, 1024 + 8),
            Vector256.LoadUnsafe(ref inputWord, 1280 + 8),
            Vector256.LoadUnsafe(ref inputWord, 1536 + 8),
            Vector256.LoadUnsafe(ref inputWord, 1792 + 8),
            ref Unsafe.Add(ref messageWord, 8));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StoreTransposed8(
        ref Vector256<uint> chainingValue,
        ref uint outputWord,
        int count)
    {
        StoreTransposed8Registers(
            chainingValue,
            Unsafe.Add(ref chainingValue, 1),
            Unsafe.Add(ref chainingValue, 2),
            Unsafe.Add(ref chainingValue, 3),
            Unsafe.Add(ref chainingValue, 4),
            Unsafe.Add(ref chainingValue, 5),
            Unsafe.Add(ref chainingValue, 6),
            Unsafe.Add(ref chainingValue, 7),
            ref outputWord,
            count);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StoreTransposed8Registers(
        Vector256<uint> v0, Vector256<uint> v1, Vector256<uint> v2, Vector256<uint> v3,
        Vector256<uint> v4, Vector256<uint> v5, Vector256<uint> v6, Vector256<uint> v7,
        ref uint outputWord,
        int count)
    {
        var ab0 = Avx2.UnpackLow(v0, v1);
        var ab2 = Avx2.UnpackHigh(v0, v1);
        var cd0 = Avx2.UnpackLow(v2, v3);
        var cd2 = Avx2.UnpackHigh(v2, v3);
        var ef0 = Avx2.UnpackLow(v4, v5);
        var ef2 = Avx2.UnpackHigh(v4, v5);
        var gh0 = Avx2.UnpackLow(v6, v7);
        var gh2 = Avx2.UnpackHigh(v6, v7);

        var abcd0 = Avx2.UnpackLow(ab0.AsUInt64(), cd0.AsUInt64()).AsUInt32();
        var abcd1 = Avx2.UnpackHigh(ab0.AsUInt64(), cd0.AsUInt64()).AsUInt32();
        var abcd2 = Avx2.UnpackLow(ab2.AsUInt64(), cd2.AsUInt64()).AsUInt32();
        var abcd3 = Avx2.UnpackHigh(ab2.AsUInt64(), cd2.AsUInt64()).AsUInt32();
        var efgh0 = Avx2.UnpackLow(ef0.AsUInt64(), gh0.AsUInt64()).AsUInt32();
        var efgh1 = Avx2.UnpackHigh(ef0.AsUInt64(), gh0.AsUInt64()).AsUInt32();
        var efgh2 = Avx2.UnpackLow(ef2.AsUInt64(), gh2.AsUInt64()).AsUInt32();
        var efgh3 = Avx2.UnpackHigh(ef2.AsUInt64(), gh2.AsUInt64()).AsUInt32();

        Avx2.Permute2x128(abcd0, efgh0, 0x20).StoreUnsafe(ref outputWord);
        if (count > 1)
        {
            Avx2.Permute2x128(abcd1, efgh1, 0x20).StoreUnsafe(ref outputWord, 8);
            if (count > 2)
            {
                Avx2.Permute2x128(abcd2, efgh2, 0x20).StoreUnsafe(ref outputWord, 16);
                if (count > 3)
                {
                    Avx2.Permute2x128(abcd3, efgh3, 0x20).StoreUnsafe(ref outputWord, 24);
                    if (count > 4)
                    {
                        Avx2.Permute2x128(abcd0, efgh0, 0x31).StoreUnsafe(ref outputWord, 32);
                        if (count > 5)
                        {
                            Avx2.Permute2x128(abcd1, efgh1, 0x31).StoreUnsafe(ref outputWord, 40);
                            if (count > 6)
                            {
                                Avx2.Permute2x128(abcd2, efgh2, 0x31).StoreUnsafe(ref outputWord, 48);
                                if (count > 7)
                                {
                                    Avx2.Permute2x128(abcd3, efgh3, 0x31).StoreUnsafe(ref outputWord, 56);
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Transpose8Registers(
        Vector256<uint> v0, Vector256<uint> v1, Vector256<uint> v2, Vector256<uint> v3,
        Vector256<uint> v4, Vector256<uint> v5, Vector256<uint> v6, Vector256<uint> v7,
        out Vector256<uint> o0, out Vector256<uint> o1, out Vector256<uint> o2, out Vector256<uint> o3,
        out Vector256<uint> o4, out Vector256<uint> o5, out Vector256<uint> o6, out Vector256<uint> o7)
    {
        var ab0 = Avx2.UnpackLow(v0, v1);
        var ab2 = Avx2.UnpackHigh(v0, v1);
        var cd0 = Avx2.UnpackLow(v2, v3);
        var cd2 = Avx2.UnpackHigh(v2, v3);
        var ef0 = Avx2.UnpackLow(v4, v5);
        var ef2 = Avx2.UnpackHigh(v4, v5);
        var gh0 = Avx2.UnpackLow(v6, v7);
        var gh2 = Avx2.UnpackHigh(v6, v7);

        var abcd0 = Avx2.UnpackLow(ab0.AsUInt64(), cd0.AsUInt64()).AsUInt32();
        var abcd1 = Avx2.UnpackHigh(ab0.AsUInt64(), cd0.AsUInt64()).AsUInt32();
        var abcd2 = Avx2.UnpackLow(ab2.AsUInt64(), cd2.AsUInt64()).AsUInt32();
        var abcd3 = Avx2.UnpackHigh(ab2.AsUInt64(), cd2.AsUInt64()).AsUInt32();
        var efgh0 = Avx2.UnpackLow(ef0.AsUInt64(), gh0.AsUInt64()).AsUInt32();
        var efgh1 = Avx2.UnpackHigh(ef0.AsUInt64(), gh0.AsUInt64()).AsUInt32();
        var efgh2 = Avx2.UnpackLow(ef2.AsUInt64(), gh2.AsUInt64()).AsUInt32();
        var efgh3 = Avx2.UnpackHigh(ef2.AsUInt64(), gh2.AsUInt64()).AsUInt32();

        o0 = Avx2.Permute2x128(abcd0, efgh0, 0x20);
        o1 = Avx2.Permute2x128(abcd1, efgh1, 0x20);
        o2 = Avx2.Permute2x128(abcd2, efgh2, 0x20);
        o3 = Avx2.Permute2x128(abcd3, efgh3, 0x20);
        o4 = Avx2.Permute2x128(abcd0, efgh0, 0x31);
        o5 = Avx2.Permute2x128(abcd1, efgh1, 0x31);
        o6 = Avx2.Permute2x128(abcd2, efgh2, 0x31);
        o7 = Avx2.Permute2x128(abcd3, efgh3, 0x31);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    private static void Transpose8Store(
        Vector256<uint> v0,
        Vector256<uint> v1,
        Vector256<uint> v2,
        Vector256<uint> v3,
        Vector256<uint> v4,
        Vector256<uint> v5,
        Vector256<uint> v6,
        Vector256<uint> v7,
        ref Vector256<uint> dst)
    {
        Transpose8Registers(
            v0, v1, v2, v3, v4, v5, v6, v7,
            out var o0, out var o1, out var o2, out var o3,
            out var o4, out var o5, out var o6, out var o7);
        dst = o0;
        Unsafe.Add(ref dst, 1) = o1;
        Unsafe.Add(ref dst, 2) = o2;
        Unsafe.Add(ref dst, 3) = o3;
        Unsafe.Add(ref dst, 4) = o4;
        Unsafe.Add(ref dst, 5) = o5;
        Unsafe.Add(ref dst, 6) = o6;
        Unsafe.Add(ref dst, 7) = o7;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Compress8Avx512VLRegisters(
        ref Vector256<uint> v0, ref Vector256<uint> v1, ref Vector256<uint> v2, ref Vector256<uint> v3,
        ref Vector256<uint> v4, ref Vector256<uint> v5, ref Vector256<uint> v6, ref Vector256<uint> v7,
        Vector256<uint> m0, Vector256<uint> m1, Vector256<uint> m2, Vector256<uint> m3,
        Vector256<uint> m4, Vector256<uint> m5, Vector256<uint> m6, Vector256<uint> m7,
        Vector256<uint> m8, Vector256<uint> m9, Vector256<uint> m10, Vector256<uint> m11,
        Vector256<uint> m12, Vector256<uint> m13, Vector256<uint> m14, Vector256<uint> m15,
        Vector256<uint> counterLow,
        Vector256<uint> counterHigh,
        uint flags)
    {
        var v8 = Vector256.Create(0x6A09E667u);
        var v9 = Vector256.Create(0xBB67AE85u);
        var v10 = Vector256.Create(0x3C6EF372u);
        var v11 = Vector256.Create(0xA54FF53Au);
        var v12 = counterLow;
        var v13 = counterHigh;
        var v14 = Vector256.Create((uint)BlockLength);
        var v15 = Vector256.Create(flags);

        Round8Avx512VL(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15);
        Round8Avx512VL(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            m2, m6, m3, m10, m7, m0, m4, m13, m1, m11, m12, m5, m9, m14, m15, m8);
        Round8Avx512VL(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            m3, m4, m10, m12, m13, m2, m7, m14, m6, m5, m9, m0, m11, m15, m8, m1);
        Round8Avx512VL(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            m10, m7, m12, m9, m14, m3, m13, m15, m4, m0, m11, m2, m5, m8, m1, m6);
        Round8Avx512VL(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            m12, m13, m9, m11, m15, m10, m14, m8, m7, m2, m5, m3, m0, m1, m6, m4);
        Round8Avx512VL(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            m9, m14, m11, m5, m8, m12, m15, m1, m13, m3, m0, m10, m2, m6, m4, m7);
        Round8Avx512VL(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            m11, m15, m5, m0, m1, m9, m8, m6, m14, m10, m2, m12, m3, m4, m7, m13);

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
    private static void Round8Avx512VL(
        ref Vector256<uint> v0, ref Vector256<uint> v1, ref Vector256<uint> v2, ref Vector256<uint> v3,
        ref Vector256<uint> v4, ref Vector256<uint> v5, ref Vector256<uint> v6, ref Vector256<uint> v7,
        ref Vector256<uint> v8, ref Vector256<uint> v9, ref Vector256<uint> v10, ref Vector256<uint> v11,
        ref Vector256<uint> v12, ref Vector256<uint> v13, ref Vector256<uint> v14, ref Vector256<uint> v15,
        Vector256<uint> m0, Vector256<uint> m1, Vector256<uint> m2, Vector256<uint> m3,
        Vector256<uint> m4, Vector256<uint> m5, Vector256<uint> m6, Vector256<uint> m7,
        Vector256<uint> m8, Vector256<uint> m9, Vector256<uint> m10, Vector256<uint> m11,
        Vector256<uint> m12, Vector256<uint> m13, Vector256<uint> m14, Vector256<uint> m15)
    {
        v0 += m0; v1 += m2; v2 += m4; v3 += m6;
        v0 += v4; v1 += v5; v2 += v6; v3 += v7;
        v12 = Avx512F.VL.RotateRight(v12 ^ v0, 16);
        v13 = Avx512F.VL.RotateRight(v13 ^ v1, 16);
        v14 = Avx512F.VL.RotateRight(v14 ^ v2, 16);
        v15 = Avx512F.VL.RotateRight(v15 ^ v3, 16);
        v8 += v12; v9 += v13; v10 += v14; v11 += v15;
        v4 = Avx512F.VL.RotateRight(v4 ^ v8, 12);
        v5 = Avx512F.VL.RotateRight(v5 ^ v9, 12);
        v6 = Avx512F.VL.RotateRight(v6 ^ v10, 12);
        v7 = Avx512F.VL.RotateRight(v7 ^ v11, 12);
        v0 += m1; v1 += m3; v2 += m5; v3 += m7;
        v0 += v4; v1 += v5; v2 += v6; v3 += v7;
        v12 = Avx512F.VL.RotateRight(v12 ^ v0, 8);
        v13 = Avx512F.VL.RotateRight(v13 ^ v1, 8);
        v14 = Avx512F.VL.RotateRight(v14 ^ v2, 8);
        v15 = Avx512F.VL.RotateRight(v15 ^ v3, 8);
        v8 += v12; v9 += v13; v10 += v14; v11 += v15;
        v4 = Avx512F.VL.RotateRight(v4 ^ v8, 7);
        v5 = Avx512F.VL.RotateRight(v5 ^ v9, 7);
        v6 = Avx512F.VL.RotateRight(v6 ^ v10, 7);
        v7 = Avx512F.VL.RotateRight(v7 ^ v11, 7);

        v0 += m8; v1 += m10; v2 += m12; v3 += m14;
        v0 += v5; v1 += v6; v2 += v7; v3 += v4;
        v15 = Avx512F.VL.RotateRight(v15 ^ v0, 16);
        v12 = Avx512F.VL.RotateRight(v12 ^ v1, 16);
        v13 = Avx512F.VL.RotateRight(v13 ^ v2, 16);
        v14 = Avx512F.VL.RotateRight(v14 ^ v3, 16);
        v10 += v15; v11 += v12; v8 += v13; v9 += v14;
        v5 = Avx512F.VL.RotateRight(v5 ^ v10, 12);
        v6 = Avx512F.VL.RotateRight(v6 ^ v11, 12);
        v7 = Avx512F.VL.RotateRight(v7 ^ v8, 12);
        v4 = Avx512F.VL.RotateRight(v4 ^ v9, 12);
        v0 += m9; v1 += m11; v2 += m13; v3 += m15;
        v0 += v5; v1 += v6; v2 += v7; v3 += v4;
        v15 = Avx512F.VL.RotateRight(v15 ^ v0, 8);
        v12 = Avx512F.VL.RotateRight(v12 ^ v1, 8);
        v13 = Avx512F.VL.RotateRight(v13 ^ v2, 8);
        v14 = Avx512F.VL.RotateRight(v14 ^ v3, 8);
        v10 += v15; v11 += v12; v8 += v13; v9 += v14;
        v5 = Avx512F.VL.RotateRight(v5 ^ v10, 7);
        v6 = Avx512F.VL.RotateRight(v6 ^ v11, 7);
        v7 = Avx512F.VL.RotateRight(v7 ^ v8, 7);
        v4 = Avx512F.VL.RotateRight(v4 ^ v9, 7);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Compress8Avx2Core(
        ref Vector256<uint> chainingValue,
        ref Vector256<uint> message,
        Vector256<uint> counterLow,
        Vector256<uint> counterHigh,
        uint flags,
        ref Vector256<uint> row3)
    {
        var v0 = chainingValue;
        var v1 = Unsafe.Add(ref chainingValue, 1);
        var v2 = Unsafe.Add(ref chainingValue, 2);
        var v3 = Unsafe.Add(ref chainingValue, 3);
        var v4 = Unsafe.Add(ref chainingValue, 4);
        var v5 = Unsafe.Add(ref chainingValue, 5);
        var v6 = Unsafe.Add(ref chainingValue, 6);
        var v7 = Unsafe.Add(ref chainingValue, 7);
        var v8 = Vector256.Create(0x6A09E667u);
        var v9 = Vector256.Create(0xBB67AE85u);
        var v10 = Vector256.Create(0x3C6EF372u);
        var v11 = Vector256.Create(0xA54FF53Au);

        // AVX2 has 16 ymm registers and the eight-way state alone needs 16 vectors, so keeping all
        // of it in locals makes the x64 JIT spill heavily. Row 3 (v12..v15) stays in caller-provided
        // memory instead, leaving rows 0-2, temporaries, and shuffle masks in registers.
        ref var v12 = ref row3;
        ref var v13 = ref Unsafe.Add(ref row3, 1);
        ref var v14 = ref Unsafe.Add(ref row3, 2);
        ref var v15 = ref Unsafe.Add(ref row3, 3);
        v12 = counterLow;
        v13 = counterHigh;
        v14 = Vector256.Create((uint)BlockLength);
        v15 = Vector256.Create(flags);

        Mix8Avx2(ref v0, ref v4, ref v8, ref v12, ref message, 0, 1);
        Mix8Avx2(ref v1, ref v5, ref v9, ref v13, ref message, 2, 3);
        Mix8Avx2(ref v2, ref v6, ref v10, ref v14, ref message, 4, 5);
        Mix8Avx2(ref v3, ref v7, ref v11, ref v15, ref message, 6, 7);
        Mix8Avx2(ref v0, ref v5, ref v10, ref v15, ref message, 8, 9);
        Mix8Avx2(ref v1, ref v6, ref v11, ref v12, ref message, 10, 11);
        Mix8Avx2(ref v2, ref v7, ref v8, ref v13, ref message, 12, 13);
        Mix8Avx2(ref v3, ref v4, ref v9, ref v14, ref message, 14, 15);

        Mix8Avx2(ref v0, ref v4, ref v8, ref v12, ref message, 2, 6);
        Mix8Avx2(ref v1, ref v5, ref v9, ref v13, ref message, 3, 10);
        Mix8Avx2(ref v2, ref v6, ref v10, ref v14, ref message, 7, 0);
        Mix8Avx2(ref v3, ref v7, ref v11, ref v15, ref message, 4, 13);
        Mix8Avx2(ref v0, ref v5, ref v10, ref v15, ref message, 1, 11);
        Mix8Avx2(ref v1, ref v6, ref v11, ref v12, ref message, 12, 5);
        Mix8Avx2(ref v2, ref v7, ref v8, ref v13, ref message, 9, 14);
        Mix8Avx2(ref v3, ref v4, ref v9, ref v14, ref message, 15, 8);

        Mix8Avx2(ref v0, ref v4, ref v8, ref v12, ref message, 3, 4);
        Mix8Avx2(ref v1, ref v5, ref v9, ref v13, ref message, 10, 12);
        Mix8Avx2(ref v2, ref v6, ref v10, ref v14, ref message, 13, 2);
        Mix8Avx2(ref v3, ref v7, ref v11, ref v15, ref message, 7, 14);
        Mix8Avx2(ref v0, ref v5, ref v10, ref v15, ref message, 6, 5);
        Mix8Avx2(ref v1, ref v6, ref v11, ref v12, ref message, 9, 0);
        Mix8Avx2(ref v2, ref v7, ref v8, ref v13, ref message, 11, 15);
        Mix8Avx2(ref v3, ref v4, ref v9, ref v14, ref message, 8, 1);

        Mix8Avx2(ref v0, ref v4, ref v8, ref v12, ref message, 10, 7);
        Mix8Avx2(ref v1, ref v5, ref v9, ref v13, ref message, 12, 9);
        Mix8Avx2(ref v2, ref v6, ref v10, ref v14, ref message, 14, 3);
        Mix8Avx2(ref v3, ref v7, ref v11, ref v15, ref message, 13, 15);
        Mix8Avx2(ref v0, ref v5, ref v10, ref v15, ref message, 4, 0);
        Mix8Avx2(ref v1, ref v6, ref v11, ref v12, ref message, 11, 2);
        Mix8Avx2(ref v2, ref v7, ref v8, ref v13, ref message, 5, 8);
        Mix8Avx2(ref v3, ref v4, ref v9, ref v14, ref message, 1, 6);

        Mix8Avx2(ref v0, ref v4, ref v8, ref v12, ref message, 12, 13);
        Mix8Avx2(ref v1, ref v5, ref v9, ref v13, ref message, 9, 11);
        Mix8Avx2(ref v2, ref v6, ref v10, ref v14, ref message, 15, 10);
        Mix8Avx2(ref v3, ref v7, ref v11, ref v15, ref message, 14, 8);
        Mix8Avx2(ref v0, ref v5, ref v10, ref v15, ref message, 7, 2);
        Mix8Avx2(ref v1, ref v6, ref v11, ref v12, ref message, 5, 3);
        Mix8Avx2(ref v2, ref v7, ref v8, ref v13, ref message, 0, 1);
        Mix8Avx2(ref v3, ref v4, ref v9, ref v14, ref message, 6, 4);

        Mix8Avx2(ref v0, ref v4, ref v8, ref v12, ref message, 9, 14);
        Mix8Avx2(ref v1, ref v5, ref v9, ref v13, ref message, 11, 5);
        Mix8Avx2(ref v2, ref v6, ref v10, ref v14, ref message, 8, 12);
        Mix8Avx2(ref v3, ref v7, ref v11, ref v15, ref message, 15, 1);
        Mix8Avx2(ref v0, ref v5, ref v10, ref v15, ref message, 13, 3);
        Mix8Avx2(ref v1, ref v6, ref v11, ref v12, ref message, 0, 10);
        Mix8Avx2(ref v2, ref v7, ref v8, ref v13, ref message, 2, 6);
        Mix8Avx2(ref v3, ref v4, ref v9, ref v14, ref message, 4, 7);

        Mix8Avx2(ref v0, ref v4, ref v8, ref v12, ref message, 11, 15);
        Mix8Avx2(ref v1, ref v5, ref v9, ref v13, ref message, 5, 0);
        Mix8Avx2(ref v2, ref v6, ref v10, ref v14, ref message, 1, 9);
        Mix8Avx2(ref v3, ref v7, ref v11, ref v15, ref message, 8, 6);
        Mix8Avx2(ref v0, ref v5, ref v10, ref v15, ref message, 14, 10);
        Mix8Avx2(ref v1, ref v6, ref v11, ref v12, ref message, 2, 12);
        Mix8Avx2(ref v2, ref v7, ref v8, ref v13, ref message, 3, 4);
        Mix8Avx2(ref v3, ref v4, ref v9, ref v14, ref message, 7, 13);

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
    private static void Mix8Avx2(
        ref Vector256<uint> a,
        ref Vector256<uint> b,
        ref Vector256<uint> c,
        ref Vector256<uint> d,
        ref Vector256<uint> message,
        int messageX,
        int messageY)
    {
        // d refers to memory here: read it once as an operand and store it once.
        // Using vpshufb for both rot16 and rot8 fits in all 16 ymm registers (12 state + d + temp + 2 masks).
        a += Unsafe.Add(ref message, messageX);
        a += b;
        var dValue = Avx2.Shuffle((d ^ a).AsByte(), RotateRight16Mask256).AsUInt32();
        c += dValue;
        b ^= c;
        b = Avx2.Or(Avx2.ShiftRightLogical(b, 12), Avx2.ShiftLeftLogical(b, 20));
        a += Unsafe.Add(ref message, messageY);
        a += b;
        dValue = Avx2.Shuffle((dValue ^ a).AsByte(), RotateRight8Mask256).AsUInt32();
        d = dValue;
        c += dValue;
        b ^= c;
        b = Avx2.Or(Avx2.ShiftRightLogical(b, 7), Avx2.ShiftLeftLogical(b, 25));
    }
}
