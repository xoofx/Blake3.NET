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
    /// <summary>
    /// Hashes sixteen complete, contiguous chunks in parallel when 512-bit vectors are available.
    /// The output is lane-major: eight chaining-value words for each input chunk.
    /// </summary>
    [SkipLocalsInit]
    internal static bool TryHash16Chunks(
        ReadOnlySpan<byte> input,
        ReadOnlySpan<uint> keyWords,
        ulong chunkCounter,
        uint flags,
        Span<uint> output)
    {
        const int Degree = 16;
        if (!Avx512F.IsSupported || input.Length < Degree * ChunkLength || output.Length < Degree * 8)
        {
            return false;
        }

        Hash16ChunksCore(
            ref MemoryMarshal.GetReference(input),
            ref MemoryMarshal.GetReference(keyWords),
            chunkCounter,
            flags,
            ref MemoryMarshal.GetReference(output));
        return true;
    }

    [SkipLocalsInit]
    internal static void HashMany16Chunks(
        ReadOnlySpan<byte> input,
        int chunkCount,
        ReadOnlySpan<uint> keyWords,
        ulong chunkCounter,
        uint flags,
        Span<uint> output)
    {
        ref var inputBase = ref Unsafe.As<byte, uint>(ref MemoryMarshal.GetReference(input));
        ref var keyWord = ref MemoryMarshal.GetReference(keyWords);

        var counterLow = Vector512.Create((uint)chunkCounter) +
            Vector512.Create(0u, 1u, 2u, 3u, 4u, 5u, 6u, 7u, 8u, 9u, 10u, 11u, 12u, 13u, 14u, 15u);
        var counterHigh = CreateCounterHigh16(chunkCounter);

        var cv0 = Vector512.Create(keyWord);
        var cv1 = Vector512.Create(Unsafe.Add(ref keyWord, 1));
        var cv2 = Vector512.Create(Unsafe.Add(ref keyWord, 2));
        var cv3 = Vector512.Create(Unsafe.Add(ref keyWord, 3));
        var cv4 = Vector512.Create(Unsafe.Add(ref keyWord, 4));
        var cv5 = Vector512.Create(Unsafe.Add(ref keyWord, 5));
        var cv6 = Vector512.Create(Unsafe.Add(ref keyWord, 6));
        var cv7 = Vector512.Create(Unsafe.Add(ref keyWord, 7));

        nuint off1 = chunkCount > 1 ? 256u : 0u;
        nuint off2 = chunkCount > 2 ? 512u : 0u;
        nuint off3 = chunkCount > 3 ? 768u : 0u;
        nuint off4 = chunkCount > 4 ? 1024u : 0u;
        nuint off5 = chunkCount > 5 ? 1280u : 0u;
        nuint off6 = chunkCount > 6 ? 1536u : 0u;
        nuint off7 = chunkCount > 7 ? 1792u : 0u;
        nuint off8 = chunkCount > 8 ? 2048u : 0u;
        nuint off9 = chunkCount > 9 ? 2304u : 0u;
        nuint off10 = chunkCount > 10 ? 2560u : 0u;
        nuint off11 = chunkCount > 11 ? 2816u : 0u;
        nuint off12 = chunkCount > 12 ? 3072u : 0u;
        nuint off13 = chunkCount > 13 ? 3328u : 0u;
        nuint off14 = chunkCount > 14 ? 3584u : 0u;
        nuint off15 = chunkCount > 15 ? 3840u : 0u;

        for (var block = 0; block < ChunkLength / BlockLength; block++)
        {
            TransposeHalf16(
                Vector512.LoadUnsafe(ref inputBase),
                Vector512.LoadUnsafe(ref inputBase, off1),
                Vector512.LoadUnsafe(ref inputBase, off2),
                Vector512.LoadUnsafe(ref inputBase, off3),
                Vector512.LoadUnsafe(ref inputBase, off4),
                Vector512.LoadUnsafe(ref inputBase, off5),
                Vector512.LoadUnsafe(ref inputBase, off6),
                Vector512.LoadUnsafe(ref inputBase, off7),
                out var lo0, out var lo1, out var lo2, out var lo3,
                out var lo4, out var lo5, out var lo6, out var lo7);
            TransposeHalf16(
                Vector512.LoadUnsafe(ref inputBase, off8),
                Vector512.LoadUnsafe(ref inputBase, off9),
                Vector512.LoadUnsafe(ref inputBase, off10),
                Vector512.LoadUnsafe(ref inputBase, off11),
                Vector512.LoadUnsafe(ref inputBase, off12),
                Vector512.LoadUnsafe(ref inputBase, off13),
                Vector512.LoadUnsafe(ref inputBase, off14),
                Vector512.LoadUnsafe(ref inputBase, off15),
                out var hi0, out var hi1, out var hi2, out var hi3,
                out var hi4, out var hi5, out var hi6, out var hi7);
            inputBase = ref Unsafe.Add(ref inputBase, 16);

            var m0 = Avx512F.Shuffle4x128(lo0, hi0, 0x88);
            var m1 = Avx512F.Shuffle4x128(lo1, hi1, 0x88);
            var m2 = Avx512F.Shuffle4x128(lo2, hi2, 0x88);
            var m3 = Avx512F.Shuffle4x128(lo3, hi3, 0x88);
            var m4 = Avx512F.Shuffle4x128(lo4, hi4, 0x88);
            var m5 = Avx512F.Shuffle4x128(lo5, hi5, 0x88);
            var m6 = Avx512F.Shuffle4x128(lo6, hi6, 0x88);
            var m7 = Avx512F.Shuffle4x128(lo7, hi7, 0x88);
            var m8 = Avx512F.Shuffle4x128(lo0, hi0, 0xDD);
            var m9 = Avx512F.Shuffle4x128(lo1, hi1, 0xDD);
            var m10 = Avx512F.Shuffle4x128(lo2, hi2, 0xDD);
            var m11 = Avx512F.Shuffle4x128(lo3, hi3, 0xDD);
            var m12 = Avx512F.Shuffle4x128(lo4, hi4, 0xDD);
            var m13 = Avx512F.Shuffle4x128(lo5, hi5, 0xDD);
            var m14 = Avx512F.Shuffle4x128(lo6, hi6, 0xDD);
            var m15 = Avx512F.Shuffle4x128(lo7, hi7, 0xDD);

            var blockFlags = flags;
            if (block == 0)
            {
                blockFlags |= ChunkStart;
            }

            if (block == (ChunkLength / BlockLength) - 1)
            {
                blockFlags |= ChunkEnd;
            }

            Compress16Registers(
                ref cv0, ref cv1, ref cv2, ref cv3, ref cv4, ref cv5, ref cv6, ref cv7,
                m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15,
                counterLow, counterHigh, blockFlags);
        }

        StoreTransposed16(cv0, cv1, cv2, cv3, cv4, cv5, cv6, cv7, ref MemoryMarshal.GetReference(output), chunkCount);
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void Hash16ChunksCore(
        ref byte input,
        ref uint keyWord,
        ulong chunkCounter,
        uint flags,
        ref uint outputWord)
    {
        ref var inputWord = ref Unsafe.As<byte, uint>(ref input);

        var counterLow = Vector512.Create((uint)chunkCounter) +
            Vector512.Create(0u, 1u, 2u, 3u, 4u, 5u, 6u, 7u, 8u, 9u, 10u, 11u, 12u, 13u, 14u, 15u);
        var counterHigh = CreateCounterHigh16(chunkCounter);

        var cv0 = Vector512.Create(keyWord);
        var cv1 = Vector512.Create(Unsafe.Add(ref keyWord, 1));
        var cv2 = Vector512.Create(Unsafe.Add(ref keyWord, 2));
        var cv3 = Vector512.Create(Unsafe.Add(ref keyWord, 3));
        var cv4 = Vector512.Create(Unsafe.Add(ref keyWord, 4));
        var cv5 = Vector512.Create(Unsafe.Add(ref keyWord, 5));
        var cv6 = Vector512.Create(Unsafe.Add(ref keyWord, 6));
        var cv7 = Vector512.Create(Unsafe.Add(ref keyWord, 7));

        for (var block = 0; block < ChunkLength / BlockLength; block++)
        {
            TransposeHalf16(
                Vector512.LoadUnsafe(ref inputWord),
                Vector512.LoadUnsafe(ref inputWord, 256),
                Vector512.LoadUnsafe(ref inputWord, 512),
                Vector512.LoadUnsafe(ref inputWord, 768),
                Vector512.LoadUnsafe(ref inputWord, 1024),
                Vector512.LoadUnsafe(ref inputWord, 1280),
                Vector512.LoadUnsafe(ref inputWord, 1536),
                Vector512.LoadUnsafe(ref inputWord, 1792),
                out var lo0, out var lo1, out var lo2, out var lo3,
                out var lo4, out var lo5, out var lo6, out var lo7);
            TransposeHalf16(
                Vector512.LoadUnsafe(ref inputWord, 2048),
                Vector512.LoadUnsafe(ref inputWord, 2304),
                Vector512.LoadUnsafe(ref inputWord, 2560),
                Vector512.LoadUnsafe(ref inputWord, 2816),
                Vector512.LoadUnsafe(ref inputWord, 3072),
                Vector512.LoadUnsafe(ref inputWord, 3328),
                Vector512.LoadUnsafe(ref inputWord, 3584),
                Vector512.LoadUnsafe(ref inputWord, 3840),
                out var hi0, out var hi1, out var hi2, out var hi3,
                out var hi4, out var hi5, out var hi6, out var hi7);
            inputWord = ref Unsafe.Add(ref inputWord, 16);

            var m0 = Avx512F.Shuffle4x128(lo0, hi0, 0x88);
            var m1 = Avx512F.Shuffle4x128(lo1, hi1, 0x88);
            var m2 = Avx512F.Shuffle4x128(lo2, hi2, 0x88);
            var m3 = Avx512F.Shuffle4x128(lo3, hi3, 0x88);
            var m4 = Avx512F.Shuffle4x128(lo4, hi4, 0x88);
            var m5 = Avx512F.Shuffle4x128(lo5, hi5, 0x88);
            var m6 = Avx512F.Shuffle4x128(lo6, hi6, 0x88);
            var m7 = Avx512F.Shuffle4x128(lo7, hi7, 0x88);
            var m8 = Avx512F.Shuffle4x128(lo0, hi0, 0xDD);
            var m9 = Avx512F.Shuffle4x128(lo1, hi1, 0xDD);
            var m10 = Avx512F.Shuffle4x128(lo2, hi2, 0xDD);
            var m11 = Avx512F.Shuffle4x128(lo3, hi3, 0xDD);
            var m12 = Avx512F.Shuffle4x128(lo4, hi4, 0xDD);
            var m13 = Avx512F.Shuffle4x128(lo5, hi5, 0xDD);
            var m14 = Avx512F.Shuffle4x128(lo6, hi6, 0xDD);
            var m15 = Avx512F.Shuffle4x128(lo7, hi7, 0xDD);

            var blockFlags = flags;
            if (block == 0)
            {
                blockFlags |= ChunkStart;
            }

            if (block == (ChunkLength / BlockLength) - 1)
            {
                blockFlags |= ChunkEnd;
            }

            Compress16Registers(
                ref cv0, ref cv1, ref cv2, ref cv3, ref cv4, ref cv5, ref cv6, ref cv7,
                m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15,
                counterLow, counterHigh, blockFlags);
        }

        StoreTransposed16All(cv0, cv1, cv2, cv3, cv4, cv5, cv6, cv7, ref outputWord);
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static bool TryCompress16Parents(
        ReadOnlySpan<uint> childChainingValues,
        int parentCount,
        ReadOnlySpan<uint> keyWords,
        uint flags,
        Span<uint> output)
    {
        const int Degree = 16;
        if (!Avx512F.IsSupported || parentCount is < 1 or > Degree)
        {
            return false;
        }

        ref var childWord = ref MemoryMarshal.GetReference(childChainingValues);
        ref var keyWord = ref MemoryMarshal.GetReference(keyWords);
        ref var outputWord = ref MemoryMarshal.GetReference(output);

        var cv0 = Vector512.Create(keyWord);
        var cv1 = Vector512.Create(Unsafe.Add(ref keyWord, 1));
        var cv2 = Vector512.Create(Unsafe.Add(ref keyWord, 2));
        var cv3 = Vector512.Create(Unsafe.Add(ref keyWord, 3));
        var cv4 = Vector512.Create(Unsafe.Add(ref keyWord, 4));
        var cv5 = Vector512.Create(Unsafe.Add(ref keyWord, 5));
        var cv6 = Vector512.Create(Unsafe.Add(ref keyWord, 6));
        var cv7 = Vector512.Create(Unsafe.Add(ref keyWord, 7));

        TransposeHalf16(
            Vector512.LoadUnsafe(ref childWord),
            Vector512.LoadUnsafe(ref childWord, parentCount > 1 ? 16u : 0u),
            Vector512.LoadUnsafe(ref childWord, parentCount > 2 ? 32u : 0u),
            Vector512.LoadUnsafe(ref childWord, parentCount > 3 ? 48u : 0u),
            Vector512.LoadUnsafe(ref childWord, parentCount > 4 ? 64u : 0u),
            Vector512.LoadUnsafe(ref childWord, parentCount > 5 ? 80u : 0u),
            Vector512.LoadUnsafe(ref childWord, parentCount > 6 ? 96u : 0u),
            Vector512.LoadUnsafe(ref childWord, parentCount > 7 ? 112u : 0u),
            out var lo0, out var lo1, out var lo2, out var lo3,
            out var lo4, out var lo5, out var lo6, out var lo7);
        TransposeHalf16(
            Vector512.LoadUnsafe(ref childWord, parentCount > 8 ? 128u : 0u),
            Vector512.LoadUnsafe(ref childWord, parentCount > 9 ? 144u : 0u),
            Vector512.LoadUnsafe(ref childWord, parentCount > 10 ? 160u : 0u),
            Vector512.LoadUnsafe(ref childWord, parentCount > 11 ? 176u : 0u),
            Vector512.LoadUnsafe(ref childWord, parentCount > 12 ? 192u : 0u),
            Vector512.LoadUnsafe(ref childWord, parentCount > 13 ? 208u : 0u),
            Vector512.LoadUnsafe(ref childWord, parentCount > 14 ? 224u : 0u),
            Vector512.LoadUnsafe(ref childWord, parentCount > 15 ? 240u : 0u),
            out var hi0, out var hi1, out var hi2, out var hi3,
            out var hi4, out var hi5, out var hi6, out var hi7);

        var m0 = Avx512F.Shuffle4x128(lo0, hi0, 0x88);
        var m1 = Avx512F.Shuffle4x128(lo1, hi1, 0x88);
        var m2 = Avx512F.Shuffle4x128(lo2, hi2, 0x88);
        var m3 = Avx512F.Shuffle4x128(lo3, hi3, 0x88);
        var m4 = Avx512F.Shuffle4x128(lo4, hi4, 0x88);
        var m5 = Avx512F.Shuffle4x128(lo5, hi5, 0x88);
        var m6 = Avx512F.Shuffle4x128(lo6, hi6, 0x88);
        var m7 = Avx512F.Shuffle4x128(lo7, hi7, 0x88);
        var m8 = Avx512F.Shuffle4x128(lo0, hi0, 0xDD);
        var m9 = Avx512F.Shuffle4x128(lo1, hi1, 0xDD);
        var m10 = Avx512F.Shuffle4x128(lo2, hi2, 0xDD);
        var m11 = Avx512F.Shuffle4x128(lo3, hi3, 0xDD);
        var m12 = Avx512F.Shuffle4x128(lo4, hi4, 0xDD);
        var m13 = Avx512F.Shuffle4x128(lo5, hi5, 0xDD);
        var m14 = Avx512F.Shuffle4x128(lo6, hi6, 0xDD);
        var m15 = Avx512F.Shuffle4x128(lo7, hi7, 0xDD);

        var zero = Vector512<uint>.Zero;
        Compress16Registers(
            ref cv0, ref cv1, ref cv2, ref cv3, ref cv4, ref cv5, ref cv6, ref cv7,
            m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15,
            zero, zero, flags | Parent);

        if (parentCount == Degree)
        {
            StoreTransposed16All(cv0, cv1, cv2, cv3, cv4, cv5, cv6, cv7, ref outputWord);
        }
        else
        {
            StoreTransposed16(cv0, cv1, cv2, cv3, cv4, cv5, cv6, cv7, ref outputWord, parentCount);
        }

        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<uint> CreateCounterHigh16(ulong chunkCounter)
    {
        if ((uint)chunkCounter <= uint.MaxValue - 15)
        {
            return Vector512.Create((uint)(chunkCounter >> 32));
        }

        return CreateCounterHigh16Overflow(chunkCounter);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Vector512<uint> CreateCounterHigh16Overflow(ulong chunkCounter) =>
        Vector512.Create(
            (uint)(chunkCounter >> 32), (uint)((chunkCounter + 1) >> 32),
            (uint)((chunkCounter + 2) >> 32), (uint)((chunkCounter + 3) >> 32),
            (uint)((chunkCounter + 4) >> 32), (uint)((chunkCounter + 5) >> 32),
            (uint)((chunkCounter + 6) >> 32), (uint)((chunkCounter + 7) >> 32),
            (uint)((chunkCounter + 8) >> 32), (uint)((chunkCounter + 9) >> 32),
            (uint)((chunkCounter + 10) >> 32), (uint)((chunkCounter + 11) >> 32),
            (uint)((chunkCounter + 12) >> 32), (uint)((chunkCounter + 13) >> 32),
            (uint)((chunkCounter + 14) >> 32), (uint)((chunkCounter + 15) >> 32));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void TransposeHalf16(
        Vector512<uint> v0, Vector512<uint> v1, Vector512<uint> v2, Vector512<uint> v3,
        Vector512<uint> v4, Vector512<uint> v5, Vector512<uint> v6, Vector512<uint> v7,
        out Vector512<uint> o0, out Vector512<uint> o1, out Vector512<uint> o2, out Vector512<uint> o3,
        out Vector512<uint> o4, out Vector512<uint> o5, out Vector512<uint> o6, out Vector512<uint> o7)
    {
        var ab0 = Avx512F.UnpackLow(v0, v1);
        var ab2 = Avx512F.UnpackHigh(v0, v1);
        var cd0 = Avx512F.UnpackLow(v2, v3);
        var cd2 = Avx512F.UnpackHigh(v2, v3);
        var ef0 = Avx512F.UnpackLow(v4, v5);
        var ef2 = Avx512F.UnpackHigh(v4, v5);
        var gh0 = Avx512F.UnpackLow(v6, v7);
        var gh2 = Avx512F.UnpackHigh(v6, v7);

        var abcd0 = Avx512F.UnpackLow(ab0.AsUInt64(), cd0.AsUInt64()).AsUInt32();
        var abcd1 = Avx512F.UnpackHigh(ab0.AsUInt64(), cd0.AsUInt64()).AsUInt32();
        var abcd2 = Avx512F.UnpackLow(ab2.AsUInt64(), cd2.AsUInt64()).AsUInt32();
        var abcd3 = Avx512F.UnpackHigh(ab2.AsUInt64(), cd2.AsUInt64()).AsUInt32();
        var efgh0 = Avx512F.UnpackLow(ef0.AsUInt64(), gh0.AsUInt64()).AsUInt32();
        var efgh1 = Avx512F.UnpackHigh(ef0.AsUInt64(), gh0.AsUInt64()).AsUInt32();
        var efgh2 = Avx512F.UnpackLow(ef2.AsUInt64(), gh2.AsUInt64()).AsUInt32();
        var efgh3 = Avx512F.UnpackHigh(ef2.AsUInt64(), gh2.AsUInt64()).AsUInt32();

        o0 = Avx512F.Shuffle4x128(abcd0, efgh0, 0x88);
        o1 = Avx512F.Shuffle4x128(abcd1, efgh1, 0x88);
        o2 = Avx512F.Shuffle4x128(abcd2, efgh2, 0x88);
        o3 = Avx512F.Shuffle4x128(abcd3, efgh3, 0x88);
        o4 = Avx512F.Shuffle4x128(abcd0, efgh0, 0xDD);
        o5 = Avx512F.Shuffle4x128(abcd1, efgh1, 0xDD);
        o6 = Avx512F.Shuffle4x128(abcd2, efgh2, 0xDD);
        o7 = Avx512F.Shuffle4x128(abcd3, efgh3, 0xDD);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StoreTransposed16All(
        Vector512<uint> v0, Vector512<uint> v1, Vector512<uint> v2, Vector512<uint> v3,
        Vector512<uint> v4, Vector512<uint> v5, Vector512<uint> v6, Vector512<uint> v7,
        ref uint outputWord)
    {
        var ab0 = Avx512F.UnpackLow(v0, v1);
        var ab2 = Avx512F.UnpackHigh(v0, v1);
        var cd0 = Avx512F.UnpackLow(v2, v3);
        var cd2 = Avx512F.UnpackHigh(v2, v3);
        var ef0 = Avx512F.UnpackLow(v4, v5);
        var ef2 = Avx512F.UnpackHigh(v4, v5);
        var gh0 = Avx512F.UnpackLow(v6, v7);
        var gh2 = Avx512F.UnpackHigh(v6, v7);

        var abcd0 = Avx512F.UnpackLow(ab0.AsUInt64(), cd0.AsUInt64()).AsUInt32();
        var abcd1 = Avx512F.UnpackHigh(ab0.AsUInt64(), cd0.AsUInt64()).AsUInt32();
        var abcd2 = Avx512F.UnpackLow(ab2.AsUInt64(), cd2.AsUInt64()).AsUInt32();
        var abcd3 = Avx512F.UnpackHigh(ab2.AsUInt64(), cd2.AsUInt64()).AsUInt32();
        var efgh0 = Avx512F.UnpackLow(ef0.AsUInt64(), gh0.AsUInt64()).AsUInt32();
        var efgh1 = Avx512F.UnpackHigh(ef0.AsUInt64(), gh0.AsUInt64()).AsUInt32();
        var efgh2 = Avx512F.UnpackLow(ef2.AsUInt64(), gh2.AsUInt64()).AsUInt32();
        var efgh3 = Avx512F.UnpackHigh(ef2.AsUInt64(), gh2.AsUInt64()).AsUInt32();

        Avx2.Permute2x128(abcd0.GetLower(), efgh0.GetLower(), 0x20).StoreUnsafe(ref outputWord, 0);
        Avx2.Permute2x128(abcd1.GetLower(), efgh1.GetLower(), 0x20).StoreUnsafe(ref outputWord, 8);
        Avx2.Permute2x128(abcd2.GetLower(), efgh2.GetLower(), 0x20).StoreUnsafe(ref outputWord, 16);
        Avx2.Permute2x128(abcd3.GetLower(), efgh3.GetLower(), 0x20).StoreUnsafe(ref outputWord, 24);
        Avx2.Permute2x128(abcd0.GetLower(), efgh0.GetLower(), 0x31).StoreUnsafe(ref outputWord, 32);
        Avx2.Permute2x128(abcd1.GetLower(), efgh1.GetLower(), 0x31).StoreUnsafe(ref outputWord, 40);
        Avx2.Permute2x128(abcd2.GetLower(), efgh2.GetLower(), 0x31).StoreUnsafe(ref outputWord, 48);
        Avx2.Permute2x128(abcd3.GetLower(), efgh3.GetLower(), 0x31).StoreUnsafe(ref outputWord, 56);

        Avx2.Permute2x128(abcd0.GetUpper(), efgh0.GetUpper(), 0x20).StoreUnsafe(ref outputWord, 64);
        Avx2.Permute2x128(abcd1.GetUpper(), efgh1.GetUpper(), 0x20).StoreUnsafe(ref outputWord, 72);
        Avx2.Permute2x128(abcd2.GetUpper(), efgh2.GetUpper(), 0x20).StoreUnsafe(ref outputWord, 80);
        Avx2.Permute2x128(abcd3.GetUpper(), efgh3.GetUpper(), 0x20).StoreUnsafe(ref outputWord, 88);
        Avx2.Permute2x128(abcd0.GetUpper(), efgh0.GetUpper(), 0x31).StoreUnsafe(ref outputWord, 96);
        Avx2.Permute2x128(abcd1.GetUpper(), efgh1.GetUpper(), 0x31).StoreUnsafe(ref outputWord, 104);
        Avx2.Permute2x128(abcd2.GetUpper(), efgh2.GetUpper(), 0x31).StoreUnsafe(ref outputWord, 112);
        Avx2.Permute2x128(abcd3.GetUpper(), efgh3.GetUpper(), 0x31).StoreUnsafe(ref outputWord, 120);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StoreTransposed16(
        Vector512<uint> v0, Vector512<uint> v1, Vector512<uint> v2, Vector512<uint> v3,
        Vector512<uint> v4, Vector512<uint> v5, Vector512<uint> v6, Vector512<uint> v7,
        ref uint outputWord,
        int count)
    {
        var ab0 = Avx512F.UnpackLow(v0, v1);
        var ab2 = Avx512F.UnpackHigh(v0, v1);
        var cd0 = Avx512F.UnpackLow(v2, v3);
        var cd2 = Avx512F.UnpackHigh(v2, v3);
        var ef0 = Avx512F.UnpackLow(v4, v5);
        var ef2 = Avx512F.UnpackHigh(v4, v5);
        var gh0 = Avx512F.UnpackLow(v6, v7);
        var gh2 = Avx512F.UnpackHigh(v6, v7);

        var abcd0 = Avx512F.UnpackLow(ab0.AsUInt64(), cd0.AsUInt64()).AsUInt32();
        var abcd1 = Avx512F.UnpackHigh(ab0.AsUInt64(), cd0.AsUInt64()).AsUInt32();
        var abcd2 = Avx512F.UnpackLow(ab2.AsUInt64(), cd2.AsUInt64()).AsUInt32();
        var abcd3 = Avx512F.UnpackHigh(ab2.AsUInt64(), cd2.AsUInt64()).AsUInt32();
        var efgh0 = Avx512F.UnpackLow(ef0.AsUInt64(), gh0.AsUInt64()).AsUInt32();
        var efgh1 = Avx512F.UnpackHigh(ef0.AsUInt64(), gh0.AsUInt64()).AsUInt32();
        var efgh2 = Avx512F.UnpackLow(ef2.AsUInt64(), gh2.AsUInt64()).AsUInt32();
        var efgh3 = Avx512F.UnpackHigh(ef2.AsUInt64(), gh2.AsUInt64()).AsUInt32();

        Avx2.Permute2x128(abcd0.GetLower(), efgh0.GetLower(), 0x20).StoreUnsafe(ref outputWord, 0);
        if (count > 1) Avx2.Permute2x128(abcd1.GetLower(), efgh1.GetLower(), 0x20).StoreUnsafe(ref outputWord, 8);
        if (count > 2) Avx2.Permute2x128(abcd2.GetLower(), efgh2.GetLower(), 0x20).StoreUnsafe(ref outputWord, 16);
        if (count > 3) Avx2.Permute2x128(abcd3.GetLower(), efgh3.GetLower(), 0x20).StoreUnsafe(ref outputWord, 24);
        if (count > 4) Avx2.Permute2x128(abcd0.GetLower(), efgh0.GetLower(), 0x31).StoreUnsafe(ref outputWord, 32);
        if (count > 5) Avx2.Permute2x128(abcd1.GetLower(), efgh1.GetLower(), 0x31).StoreUnsafe(ref outputWord, 40);
        if (count > 6) Avx2.Permute2x128(abcd2.GetLower(), efgh2.GetLower(), 0x31).StoreUnsafe(ref outputWord, 48);
        if (count > 7) Avx2.Permute2x128(abcd3.GetLower(), efgh3.GetLower(), 0x31).StoreUnsafe(ref outputWord, 56);
        if (count > 8) Avx2.Permute2x128(abcd0.GetUpper(), efgh0.GetUpper(), 0x20).StoreUnsafe(ref outputWord, 64);
        if (count > 9) Avx2.Permute2x128(abcd1.GetUpper(), efgh1.GetUpper(), 0x20).StoreUnsafe(ref outputWord, 72);
        if (count > 10) Avx2.Permute2x128(abcd2.GetUpper(), efgh2.GetUpper(), 0x20).StoreUnsafe(ref outputWord, 80);
        if (count > 11) Avx2.Permute2x128(abcd3.GetUpper(), efgh3.GetUpper(), 0x20).StoreUnsafe(ref outputWord, 88);
        if (count > 12) Avx2.Permute2x128(abcd0.GetUpper(), efgh0.GetUpper(), 0x31).StoreUnsafe(ref outputWord, 96);
        if (count > 13) Avx2.Permute2x128(abcd1.GetUpper(), efgh1.GetUpper(), 0x31).StoreUnsafe(ref outputWord, 104);
        if (count > 14) Avx2.Permute2x128(abcd2.GetUpper(), efgh2.GetUpper(), 0x31).StoreUnsafe(ref outputWord, 112);
        if (count > 15) Avx2.Permute2x128(abcd3.GetUpper(), efgh3.GetUpper(), 0x31).StoreUnsafe(ref outputWord, 120);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Compress16Registers(
        ref Vector512<uint> v0, ref Vector512<uint> v1, ref Vector512<uint> v2, ref Vector512<uint> v3,
        ref Vector512<uint> v4, ref Vector512<uint> v5, ref Vector512<uint> v6, ref Vector512<uint> v7,
        Vector512<uint> m0, Vector512<uint> m1, Vector512<uint> m2, Vector512<uint> m3,
        Vector512<uint> m4, Vector512<uint> m5, Vector512<uint> m6, Vector512<uint> m7,
        Vector512<uint> m8, Vector512<uint> m9, Vector512<uint> m10, Vector512<uint> m11,
        Vector512<uint> m12, Vector512<uint> m13, Vector512<uint> m14, Vector512<uint> m15,
        Vector512<uint> counterLow,
        Vector512<uint> counterHigh,
        uint flags)
    {
        var v8 = Vector512.Create(0x6A09E667u);
        var v9 = Vector512.Create(0xBB67AE85u);
        var v10 = Vector512.Create(0x3C6EF372u);
        var v11 = Vector512.Create(0xA54FF53Au);
        var v12 = counterLow;
        var v13 = counterHigh;
        var v14 = Vector512.Create((uint)BlockLength);
        var v15 = Vector512.Create(flags);

        // Round 0
        Round16(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10, m11, m12, m13, m14, m15);

        // Round 1
        Round16(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            m2, m6, m3, m10, m7, m0, m4, m13, m1, m11, m12, m5, m9, m14, m15, m8);

        // Round 2
        Round16(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            m3, m4, m10, m12, m13, m2, m7, m14, m6, m5, m9, m0, m11, m15, m8, m1);

        // Round 3
        Round16(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            m10, m7, m12, m9, m14, m3, m13, m15, m4, m0, m11, m2, m5, m8, m1, m6);

        // Round 4
        Round16(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            m12, m13, m9, m11, m15, m10, m14, m8, m7, m2, m5, m3, m0, m1, m6, m4);

        // Round 5
        Round16(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            m9, m14, m11, m5, m8, m12, m15, m1, m13, m3, m0, m10, m2, m6, m4, m7);

        // Round 6
        Round16(ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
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
    private static void Round16(
        ref Vector512<uint> v0, ref Vector512<uint> v1, ref Vector512<uint> v2, ref Vector512<uint> v3,
        ref Vector512<uint> v4, ref Vector512<uint> v5, ref Vector512<uint> v6, ref Vector512<uint> v7,
        ref Vector512<uint> v8, ref Vector512<uint> v9, ref Vector512<uint> v10, ref Vector512<uint> v11,
        ref Vector512<uint> v12, ref Vector512<uint> v13, ref Vector512<uint> v14, ref Vector512<uint> v15,
        Vector512<uint> m0, Vector512<uint> m1, Vector512<uint> m2, Vector512<uint> m3,
        Vector512<uint> m4, Vector512<uint> m5, Vector512<uint> m6, Vector512<uint> m7,
        Vector512<uint> m8, Vector512<uint> m9, Vector512<uint> m10, Vector512<uint> m11,
        Vector512<uint> m12, Vector512<uint> m13, Vector512<uint> m14, Vector512<uint> m15)
    {
        // Column step (4 independent G columns interleaved)
        v0 += m0; v1 += m2; v2 += m4; v3 += m6;
        v0 += v4; v1 += v5; v2 += v6; v3 += v7;
        v12 = Avx512F.RotateRight(v12 ^ v0, 16);
        v13 = Avx512F.RotateRight(v13 ^ v1, 16);
        v14 = Avx512F.RotateRight(v14 ^ v2, 16);
        v15 = Avx512F.RotateRight(v15 ^ v3, 16);
        v8 += v12; v9 += v13; v10 += v14; v11 += v15;
        v4 = Avx512F.RotateRight(v4 ^ v8, 12);
        v5 = Avx512F.RotateRight(v5 ^ v9, 12);
        v6 = Avx512F.RotateRight(v6 ^ v10, 12);
        v7 = Avx512F.RotateRight(v7 ^ v11, 12);
        v0 += m1; v1 += m3; v2 += m5; v3 += m7;
        v0 += v4; v1 += v5; v2 += v6; v3 += v7;
        v12 = Avx512F.RotateRight(v12 ^ v0, 8);
        v13 = Avx512F.RotateRight(v13 ^ v1, 8);
        v14 = Avx512F.RotateRight(v14 ^ v2, 8);
        v15 = Avx512F.RotateRight(v15 ^ v3, 8);
        v8 += v12; v9 += v13; v10 += v14; v11 += v15;
        v4 = Avx512F.RotateRight(v4 ^ v8, 7);
        v5 = Avx512F.RotateRight(v5 ^ v9, 7);
        v6 = Avx512F.RotateRight(v6 ^ v10, 7);
        v7 = Avx512F.RotateRight(v7 ^ v11, 7);

        // Diagonal step (4 independent G diagonals interleaved)
        v0 += m8; v1 += m10; v2 += m12; v3 += m14;
        v0 += v5; v1 += v6; v2 += v7; v3 += v4;
        v15 = Avx512F.RotateRight(v15 ^ v0, 16);
        v12 = Avx512F.RotateRight(v12 ^ v1, 16);
        v13 = Avx512F.RotateRight(v13 ^ v2, 16);
        v14 = Avx512F.RotateRight(v14 ^ v3, 16);
        v10 += v15; v11 += v12; v8 += v13; v9 += v14;
        v5 = Avx512F.RotateRight(v5 ^ v10, 12);
        v6 = Avx512F.RotateRight(v6 ^ v11, 12);
        v7 = Avx512F.RotateRight(v7 ^ v8, 12);
        v4 = Avx512F.RotateRight(v4 ^ v9, 12);
        v0 += m9; v1 += m11; v2 += m13; v3 += m15;
        v0 += v5; v1 += v6; v2 += v7; v3 += v4;
        v15 = Avx512F.RotateRight(v15 ^ v0, 8);
        v12 = Avx512F.RotateRight(v12 ^ v1, 8);
        v13 = Avx512F.RotateRight(v13 ^ v2, 8);
        v14 = Avx512F.RotateRight(v14 ^ v3, 8);
        v10 += v15; v11 += v12; v8 += v13; v9 += v14;
        v5 = Avx512F.RotateRight(v5 ^ v10, 7);
        v6 = Avx512F.RotateRight(v6 ^ v11, 7);
        v7 = Avx512F.RotateRight(v7 ^ v8, 7);
        v4 = Avx512F.RotateRight(v4 ^ v9, 7);
    }

}
