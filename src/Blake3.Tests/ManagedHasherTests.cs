extern alias ManagedBlake3;

using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using ManagedHash = ManagedBlake3::Blake3.Hash;
using ManagedHasher = ManagedBlake3::Blake3.Hasher;
using NUnit.Framework;

namespace Blake3.Tests;

/// <summary>
/// Differential and boundary tests for <see cref="ManagedHasher"/>.
/// </summary>
public class ManagedHasherTests
{
    private const string VectorContext = "BLAKE3 2019-12-27 16:29:52 test vectors context";
    private static readonly byte[] VectorKey = Encoding.ASCII.GetBytes("whats the Elvish word for friend");

    private static readonly int[] BoundaryLengths =
    [
        0, 1, 2, 3, 4, 5, 6, 7, 8, 15, 16, 31, 32, 63, 64, 65, 100,
        127, 128, 129, 255, 512, 960, 1000, 1023, 1024, 1025, 2048, 2049,
        3072, 3073, 4096, 4097, 5120, 5121, 6144, 6145, 7168, 7169, 8192,
        8193, 16383, 16384, 16385, 31743, 31744, 31745, 102400,
    ];

    // Mirrors the upstream BLAKE3 test_compare_update_multiple cases through four chunks.
    private static readonly int[] IncrementalUpdateLengths =
    [
        0, 1, 2, 3, 4, 5, 6, 7, 8, 63, 64, 65, 127, 128, 129,
        1023, 1024, 1025, 2048, 2049, 3072, 3073, 4096,
    ];

    [Test]
    public void SmallWritesMatchNativeAcrossBlockAndChunkBoundaries()
    {
        var input = CreateVectorInput(1040);
        using var managed = ManagedHasher.NewKeyed(VectorKey);
        using var native = Hasher.NewKeyed(VectorKey);
        var offset = 0;
        ReadOnlySpan<int> widths = [1, 1, 2, 4, 8];
        while (offset < input.Length)
        {
            foreach (var width in widths)
            {
                managed.Update(input.AsSpan(offset, width));
                offset += width;
            }

            managed.Update(ReadOnlySpan<byte>.Empty);
            native.Update(input.AsSpan(offset - 16, 16));
            AssertManagedHashEqualsNative(managed.Finalize(), native.Finalize(), $"Length {offset}");
        }
    }

    [Test]
    public void ResetAcrossFirstChunkBoundaryMatchesNative()
    {
        var input = CreateVectorInput(4097);
        using var managed = ManagedHasher.NewKeyed(VectorKey);
        foreach (var length in new[] { 0, 1024, 1025, 64, 4097, 1024 })
        {
            managed.Reset();
            using var native = Hasher.NewKeyed(VectorKey);
            native.Update(input.AsSpan(0, length));
            managed.Update(input.AsSpan(0, length));
            AssertManagedHashEqualsNative(managed.Finalize(), native.Finalize(), $"Length {length}");
        }
    }

    [Test]
    public void OfficialEmptyInputVectorMatches()
    {
        const string expected =
            "af1349b9f5f9a1a6a0404dea36dcc9499bcb25c9adc112b7cc9a93cae41f3262" +
            "e00f03e7b69af26b7faaf09fcd333050338ddfe085b8cc869ca98b206c08243a" +
            "26f5487789e8f660afe6c99ef9e0c52b92e7393024a80459cf91f476f9ffdbd" +
            "a7001c22e159b402631f277ca96f2defdf1078282314e763699a31c5363165421" +
            "cce14d";
        var output = new byte[131];

        ManagedHasher.Hash(ReadOnlySpan<byte>.Empty, output);

        Assert.That(Convert.ToHexStringLower(output), Is.EqualTo(expected));

        var nativeDigest = Hasher.Hash(ReadOnlySpan<byte>.Empty);
        Assert.That(nativeDigest.AsSpan().SequenceEqual(output.AsSpan(0, Hash.Size)), Is.True);

        var destination = new byte[Hash.Size];
        Hasher.Hash(ReadOnlySpan<byte>.Empty, destination);
        Assert.That(destination, Is.EqualTo(output[..Hash.Size]));
    }

    [TestCase(false, TestName = "ManagedOfficialVectorsMatch")]
    [TestCase(true, TestName = "NativeOfficialVectorsMatch")]
    public void AllOfficialVectorsMatch(bool native)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "test_vectors.json")));
        var root = document.RootElement;
        var key = Encoding.ASCII.GetBytes(root.GetProperty("key").GetString()!);
        var context = root.GetProperty("context_string").GetString()!;

        foreach (var testCase in root.GetProperty("cases").EnumerateArray())
        {
            var inputLength = testCase.GetProperty("input_len").GetInt32();
            var input = CreateVectorInput(inputLength);
            var expectedHash = Convert.FromHexString(testCase.GetProperty("hash").GetString()!);
            var expectedKeyedHash = Convert.FromHexString(testCase.GetProperty("keyed_hash").GetString()!);
            var expectedDeriveKey = Convert.FromHexString(testCase.GetProperty("derive_key").GetString()!);
            var actualHash = new byte[expectedHash.Length];
            var actualKeyedHash = new byte[expectedKeyedHash.Length];
            var actualDeriveKey = new byte[expectedDeriveKey.Length];
            byte[] keyedDigest;
            byte[] derivedKey;

            if (native)
            {
                Hasher.Hash(input, actualHash);
                keyedDigest = Hasher.HashKeyed(key, input).AsSpan().ToArray();
                derivedKey = Hasher.DeriveKey(context, input).AsSpan().ToArray();
                using var keyedHasher = Hasher.NewKeyed(key);
                keyedHasher.Update(input);
                keyedHasher.Finalize(actualKeyedHash);
                using var deriveHasher = Hasher.NewDeriveKey(context);
                deriveHasher.Update(input);
                deriveHasher.Finalize(actualDeriveKey);
            }
            else
            {
                ManagedHasher.Hash(input, actualHash);
                keyedDigest = ManagedHasher.HashKeyed(key, input).AsSpan().ToArray();
                derivedKey = ManagedHasher.DeriveKey(context, input).AsSpan().ToArray();
                using var keyedHasher = ManagedHasher.NewKeyed(key);
                keyedHasher.Update(input);
                keyedHasher.Finalize(actualKeyedHash);
                using var deriveHasher = ManagedHasher.NewDeriveKey(context);
                deriveHasher.Update(input);
                deriveHasher.Finalize(actualDeriveKey);
            }

            var digest = native ? Hasher.Hash(input).AsSpan().ToArray() : ManagedHasher.Hash(input).AsSpan().ToArray();
            Assert.Multiple(() =>
            {
                Assert.That(actualHash, Is.EqualTo(expectedHash), $"regular input_len={inputLength}");
                Assert.That(actualKeyedHash, Is.EqualTo(expectedKeyedHash), $"keyed input_len={inputLength}");
                Assert.That(actualDeriveKey, Is.EqualTo(expectedDeriveKey), $"derive input_len={inputLength}");
                Assert.That(digest, Is.EqualTo(expectedHash[..Hash.Size]), $"default output input_len={inputLength}");
                Assert.That(keyedDigest, Is.EqualTo(expectedKeyedHash[..Hash.Size]), $"one-shot keyed input_len={inputLength}");
                Assert.That(derivedKey, Is.EqualTo(expectedDeriveKey[..Hash.Size]), $"one-shot derive input_len={inputLength}");
            });
        }
    }

    [TestCaseSource(nameof(BoundaryLengths))]
    public void RegularHashMatchesNativeAtBoundaries(int length)
    {
        var input = CreateVectorInput(length);
        var nativeOutput = new byte[131];
        var managedOutput = new byte[131];

        Hasher.Hash(input, nativeOutput);
        ManagedHasher.Hash(input, managedOutput);

        Assert.That(managedOutput, Is.EqualTo(nativeOutput));
        AssertManagedHashEqualsNative(ManagedHasher.Hash(input), Hasher.Hash(input));
    }

    [Test]
    public void OneShotAndStreamingEveryChunkCountUpTo32MatchesNative()
    {
        int[] offsets = [0, 1, 63, 64, 513];
        for (var chunks = 1; chunks <= 32; chunks++)
        {
            foreach (var offset in offsets)
            {
                var length = (chunks * 1024) + offset;
                var input = CreateVectorInput(length);
                var expected = Hasher.Hash(input);

                AssertManagedHashEqualsNative(
                    ManagedHasher.Hash(input),
                    expected,
                    $"One-shot length={length}");

                using var streaming = ManagedHasher.New();
                streaming.Update(input);
                AssertManagedHashEqualsNative(
                    streaming.Finalize(),
                    expected,
                    $"Streaming length={length}");
            }
        }
    }

    [TestCase(32767)]
    [TestCase(32768)]
    [TestCase(32769)]
    [TestCase(65535)]
    [TestCase(65536)]
    [TestCase(65537)]
    [TestCase(1000000)]
    public void OneShotWideSubtreesMatchNative(int length)
    {
        var input = CreateVectorInput(length);
        var nativeOutput = new byte[131];
        var managedOutput = new byte[131];

        Hasher.Hash(input, nativeOutput);
        ManagedHasher.Hash(input, managedOutput);

        Assert.Multiple(() =>
        {
            Assert.That(managedOutput, Is.EqualTo(nativeOutput));
            AssertManagedHashEqualsNative(ManagedHasher.Hash(input), Hasher.Hash(input));
        });
    }

    [TestCaseSource(nameof(BoundaryLengths))]
    public void FragmentedUpdatesMatchNative(int length)
    {
        var input = CreateVectorInput(length);
        using var managed = ManagedHasher.New();
        var position = 0;
        var nextWrite = 1;
        while (position < input.Length)
        {
            var take = Math.Min(nextWrite, input.Length - position);
            managed.Update(input.AsSpan(position, take));
            position += take;
            nextWrite = (nextWrite * 3) % 1600 + 1;
        }

        AssertManagedHashEqualsNative(managed.Finalize(), Hasher.Hash(input));

        var first = managed.Finalize();
        managed.Update(new byte[] { 0xA5 });
        var extendedInput = input.Append((byte)0xA5).ToArray();
        Assert.Multiple(() =>
        {
            AssertManagedHashEqualsNative(ManagedHasher.Hash(extendedInput), Hasher.Hash(extendedInput), "One-shot extended input must match");
            AssertManagedHashEqualsNative(first, Hasher.Hash(input), "Finalization must be idempotent");
            AssertManagedHashEqualsNative(managed.Finalize(), Hasher.Hash(extendedInput), "Updates after finalization must be accepted");
        });
    }

    [Test]
    public void EveryPairOfBoundaryUpdatesMatchesNative()
    {
        const int OutputLength = 303;
        foreach (var firstLength in IncrementalUpdateLengths)
        {
            foreach (var secondLength in IncrementalUpdateLengths)
            {
                var input = CreateVectorInput(firstLength + secondLength);
                var expected = new byte[OutputLength];
                var actual = new byte[OutputLength];
                Hasher.Hash(input, expected);

                using var managed = ManagedHasher.New();
                managed.Update(input.AsSpan(0, firstLength));
                managed.Update(input.AsSpan(firstLength, secondLength));
                managed.Finalize(actual);

                Assert.That(actual, Is.EqualTo(expected),
                    $"firstLength={firstLength}, secondLength={secondLength}");
            }
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(64)]
    [TestCase(1024)]
    [TestCase(1025)]
    [TestCase(16384)]
    public void KeyedAndDeriveKeyModesMatchNative(int length)
    {
        var input = CreateVectorInput(length);

        using var nativeKeyed = Hasher.NewKeyed(VectorKey);
        using var managedKeyed = ManagedHasher.NewKeyed(VectorKey);
        nativeKeyed.Update(input);
        managedKeyed.Update(input);

        using var nativeDerived = Hasher.NewDeriveKey(VectorContext);
        using var managedDerived = ManagedHasher.NewDeriveKey(VectorContext);
        nativeDerived.Update(input);
        managedDerived.Update(input);

        Assert.Multiple(() =>
        {
            AssertManagedHashEqualsNative(managedKeyed.Finalize(), nativeKeyed.Finalize());
            AssertManagedHashEqualsNative(managedDerived.Finalize(), nativeDerived.Finalize());
        });
    }

    [TestCase(0)]
    [TestCase(64)]
    [TestCase(1024)]
    [TestCase(1025)]
    [TestCase(4097)]
    public void DefaultDigestMatchesNativeInUnalignedSlice(int length)
    {
        var input = CreateVectorInput(length);
        using var native = Hasher.NewKeyed(VectorKey);
        using var managed = ManagedHasher.NewKeyed(VectorKey);
        native.Update(input);
        managed.Update(input);

        foreach (var offset in new[] { 0UL, 1UL, 63UL })
        {
            var expected = CreateVectorInput(Hash.Size + 2);
            var actual = expected.ToArray();
            native.Finalize(offset, expected.AsSpan(1, Hash.Size));
            managed.Finalize(offset, actual.AsSpan(1, Hash.Size));
            Assert.That(actual, Is.EqualTo(expected), $"offset={offset}");
        }
    }

    [Test]
    public void XofSeekResetJoinAndGenericUpdatesMatchNative()
    {
        var input = CreateVectorInput(4097);
        using var native = Hasher.New();
        using var managed = ManagedHasher.New();
        native.UpdateWithJoin(input.AsSpan(0, 1000));
        managed.UpdateWithJoin(input.AsSpan(0, 1000));
        native.Update(input.AsSpan(1000));
        managed.Update(input.AsSpan(1000));

        foreach (var (offset, length) in new[] { (0L, 0), (0L, 1), (1L, 63), (63L, 131), (64L, 128), (1025L, 257) })
        {
            var nativeOutput = new byte[length];
            var managedOutput = new byte[length];
            native.Finalize(offset, nativeOutput);
            managed.Finalize(offset, managedOutput);
            Assert.That(managedOutput, Is.EqualTo(nativeOutput), $"offset={offset}, length={length}");
        }

        var highOffset = ((ulong)uint.MaxValue * 64) + 31;
        var nativeHighOutput = new byte[131];
        var managedHighOutput = new byte[131];
        native.Finalize(highOffset, nativeHighOutput);
        managed.Finalize(highOffset, managedHighOutput);
        Assert.That(managedHighOutput, Is.EqualTo(nativeHighOutput), $"offset={highOffset}, length=131");

        native.Reset();
        managed.Reset();
        var values = new uint[] { 0, 1, 0x12345678, uint.MaxValue };
        native.Update<uint>(values);
        managed.Update<uint>(values);
        AssertManagedHashEqualsNative(managed.Finalize(), native.Finalize());
        Assert.That(ManagedHasher.Hash(MemoryMarshal.AsBytes(values.AsSpan())), Is.EqualTo(managed.Finalize()));
    }

    [Test]
    public void ResetPreservesKeyedAndDeriveKeyModes()
    {
        var discardedInput = CreateVectorInput((3 * 1024) + 7);
        var input = CreateVectorInput(1027);

        using var nativeKeyed = Hasher.NewKeyed(VectorKey);
        using var managedKeyed = ManagedHasher.NewKeyed(VectorKey);
        managedKeyed.Update(discardedInput);
        managedKeyed.Reset();
        nativeKeyed.Update(input);
        managedKeyed.Update(input);

        using var nativeDerived = Hasher.NewDeriveKey(VectorContext);
        using var managedDerived = ManagedHasher.NewDeriveKey(VectorContext);
        managedDerived.Update(discardedInput);
        managedDerived.Reset();
        nativeDerived.Update(input);
        managedDerived.Update(input);

        Assert.Multiple(() =>
        {
            AssertManagedHashEqualsNative(managedKeyed.Finalize(), nativeKeyed.Finalize());
            AssertManagedHashEqualsNative(managedDerived.Finalize(), nativeDerived.Finalize());
        });
    }

    [TestCase(262143)]
    [TestCase(262144)]
    [TestCase(300123)]
    [TestCase(524288)]
    [TestCase(1000000)]
    [TestCase(1048576)]
    [TestCase(1048577)]
    [TestCase(2500123)]
    public void ParallelUpdateMatchesOrderedUpdateAtLargeBoundaries(int length)
    {
        var input = CreateVectorInput(length);
        using var ordered = ManagedHasher.New();
        using var joined = ManagedHasher.New();
        ordered.Update(input);
        joined.UpdateWithJoin(input);

        var orderedOutput = new byte[257];
        var joinedOutput = new byte[257];
        ordered.Finalize(63, orderedOutput);
        joined.Finalize(63, joinedOutput);

        Assert.Multiple(() =>
        {
            Assert.That(joinedOutput, Is.EqualTo(orderedOutput));
            AssertManagedHashEqualsNative(joined.Finalize(), Hasher.Hash(input));
        });
    }

    [TestCase(3 * 1024)]
    [TestCase((3 * 1024) + 17)]
    public void ParallelUpdatePreservesPartialChunksTreeOrderAndLaterUpdates(int prefixLength)
    {
        const int FirstParallelLength = 900123;
        const int SecondParallelLength = 700321;
        const int TailLength = 29;
        var input = CreateVectorInput(prefixLength + FirstParallelLength + SecondParallelLength + TailLength);
        using var ordered = ManagedHasher.New();
        using var joined = ManagedHasher.New();

        ordered.Update(input);
        joined.Update(input.AsSpan(0, prefixLength));
        joined.UpdateWithJoin(input.AsSpan(prefixLength, FirstParallelLength));
        joined.UpdateWithJoin(input.AsSpan(prefixLength + FirstParallelLength, SecondParallelLength));
        joined.Update(input.AsSpan(prefixLength + FirstParallelLength + SecondParallelLength, TailLength));

        var firstOutput = joined.Finalize();
        Assert.That(firstOutput, Is.EqualTo(ordered.Finalize()));
        Assert.That(joined.Finalize(), Is.EqualTo(firstOutput), "Finalization must remain idempotent");

        byte[] suffix = [0xA5, 0x5A, 0x11, 0x22, 0x33];
        ordered.Update(suffix);
        joined.Update(suffix);
        Assert.That(joined.Finalize(), Is.EqualTo(ordered.Finalize()), "Updates after finalization must be accepted");
    }

    [Test]
    public void ParallelKeyedDerivedAndGenericUpdatesMatchOrderedUpdates()
    {
        var input = CreateVectorInput(700123);
        using var orderedKeyed = ManagedHasher.NewKeyed(VectorKey);
        using var joinedKeyed = ManagedHasher.NewKeyed(VectorKey);
        orderedKeyed.Update(input);
        joinedKeyed.UpdateWithJoin(input);

        using var orderedDerived = ManagedHasher.NewDeriveKey(VectorContext);
        using var joinedDerived = ManagedHasher.NewDeriveKey(VectorContext);
        orderedDerived.Update(input);
        joinedDerived.UpdateWithJoin(input);

        var values = Enumerable.Range(0, 100003).Select(index => unchecked((uint)(index * 2654435761u))).ToArray();
        using var orderedGeneric = ManagedHasher.New();
        using var joinedGeneric = ManagedHasher.New();
        orderedGeneric.Update<uint>(values);
        joinedGeneric.UpdateWithJoin<uint>(values);

        Assert.Multiple(() =>
        {
            Assert.That(joinedKeyed.Finalize(), Is.EqualTo(orderedKeyed.Finalize()));
            Assert.That(joinedDerived.Finalize(), Is.EqualTo(orderedDerived.Finalize()));
            Assert.That(joinedGeneric.Finalize(), Is.EqualTo(orderedGeneric.Finalize()));
        });
    }

    [Test]
    public void ParallelUpdateMatchesEveryStartingChunkAlignment()
    {
        const int ParallelLength = 300123;
        for (var prefixChunks = 0; prefixChunks < 32; prefixChunks++)
        {
            var prefixLength = (prefixChunks * 1024) + 17;
            var input = CreateVectorInput(prefixLength + ParallelLength);
            using var ordered = ManagedHasher.New();
            using var joined = ManagedHasher.New();
            ordered.Update(input);
            joined.Update(input.AsSpan(0, prefixLength));
            joined.UpdateWithJoin(input.AsSpan(prefixLength));

            Assert.That(joined.Finalize(), Is.EqualTo(ordered.Finalize()), $"Prefix chunks: {prefixChunks}");
        }
    }

    [Test]
    public void OneShotModesMatchAcrossContextAndInputBoundaries()
    {
        Assert.That(ManagedHasher.KeySize, Is.EqualTo(32));
        Assert.That(Hasher.KeySize, Is.EqualTo(ManagedHasher.KeySize));
        var input = CreateVectorInput(1024 * 1024 + 19);
        var key = CreateVectorInput(Hasher.KeySize + 1);
        AssertManagedHashEqualsNative(ManagedHasher.HashKeyed(key.AsSpan(1), input), Hasher.HashKeyed(key.AsSpan(1), input));

        foreach (var context in new[] { "", "κλειδί 🔑", new string('x', 1025) })
        {
            var bytes = Encoding.UTF8.GetBytes(context);
            using var native = Hasher.NewDeriveKey(context);
            native.Update(input);
            var expected = native.Finalize();
            AssertManagedHashEqualsNative(ManagedHasher.DeriveKey(context, input), expected);
            AssertManagedHashEqualsNative(ManagedHasher.DeriveKey(bytes, input), expected);
            Assert.That(Hasher.DeriveKey(context, input), Is.EqualTo(expected));
            Assert.That(Hasher.DeriveKey(bytes, input), Is.EqualTo(expected));
        }

        byte[] invalidUtf8 = [0x66, 0x80, 0x80, 0x6F];
        var normalized = Encoding.UTF8.GetString(invalidUtf8);
        var empty = ReadOnlySpan<byte>.Empty;
        AssertManagedHashEqualsNative(ManagedHasher.DeriveKey(invalidUtf8, empty), Hasher.DeriveKey(normalized, empty));
        AssertManagedHashEqualsNative(ManagedHasher.DeriveKey(normalized, empty), Hasher.DeriveKey(invalidUtf8, empty));
        AssertManagedHashEqualsNative(ManagedHasher.DeriveKey(empty, empty), Hasher.DeriveKey(empty, empty));
    }

    [Test]
    public void OneShotModesRejectInvalidKeysAndNullContexts()
    {
        foreach (var length in new[] { 0, Hasher.KeySize - 1, Hasher.KeySize + 1 })
        {
            var key = new byte[length];
            Assert.Throws<ArgumentOutOfRangeException>(() => Hasher.HashKeyed(key, []));
            Assert.Throws<ArgumentOutOfRangeException>(() => ManagedHasher.HashKeyed(key, []));
        }
        Assert.Throws<ArgumentNullException>(() => Hasher.DeriveKey((string)null, []));
        Assert.Throws<ArgumentNullException>(() => ManagedHasher.DeriveKey((string)null, []));
    }

    [Test]
    public void EmptyDeriveKeyByteContextMatchesEmptyString()
    {
        using var native = Hasher.NewDeriveKey(ReadOnlySpan<byte>.Empty);
        using var managed = ManagedHasher.NewDeriveKey(string.Empty);
        native.Update("input"u8);
        managed.Update("input"u8);
        AssertManagedHashEqualsNative(managed.Finalize(), native.Finalize());
    }

    [Test]
    public void DeriveKeyByteContextUsesNativeLossyUtf8Semantics()
    {
        byte[] invalidUtf8 = [0x66, 0x80, 0x80, 0x6F];
        using var native = Hasher.NewDeriveKey(invalidUtf8);
        using var managed = ManagedHasher.NewDeriveKey(invalidUtf8);

        AssertManagedHashEqualsNative(managed.Finalize(), native.Finalize());
    }

    [TestCase("")]
    [TestCase("BLAKE3 managed context \u2026 \u2603 \u2014 \ud83d\udd11")]
    [TestCase("context with unpaired surrogate \ud800")]
    public void DeriveKeyStringContextMatchesNativeForUnicode(string context)
    {
        using var native = Hasher.NewDeriveKey(context);
        using var managed = ManagedHasher.NewDeriveKey(context);
        var input = CreateVectorInput(1025);
        native.Update(input);
        managed.Update(input);

        AssertManagedHashEqualsNative(managed.Finalize(), native.Finalize());
    }

    [Test]
    public void CreatingHasherDoesNotAllocateInternalBuffers()
    {
        const int iterationCount = 128;
        using (var warmup = ManagedHasher.New())
        {
        }

        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        for (var iteration = 0; iteration < iterationCount; iteration++)
        {
            using var hasher = ManagedHasher.New();
        }

        var allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        // The Hasher reference itself is allocated, but its internal buffers should be pooled.
        Assert.That(allocatedBytes, Is.LessThan(256L * iterationCount));
    }

    [Test]
    public void DisposedHasherRejectsOperations()
    {
        var hasher = ManagedHasher.New();
        hasher.Dispose();

        Assert.Multiple(() =>
        {
            Assert.Throws<ObjectDisposedException>(() => hasher.Update([1]));
            Assert.Throws<ObjectDisposedException>(() => hasher.Update<int>([1]));
            Assert.Throws<ObjectDisposedException>(() => hasher.UpdateWithJoin([1]));
            Assert.Throws<ObjectDisposedException>(() => hasher.UpdateWithJoin<int>([1]));
            Assert.Throws<ObjectDisposedException>(() => hasher.Finalize());
            Assert.Throws<ObjectDisposedException>(() => hasher.Finalize(new byte[1]));
            Assert.Throws<ObjectDisposedException>(() => hasher.Finalize(0L, new byte[1]));
            Assert.Throws<ObjectDisposedException>(() => hasher.Finalize(0UL, new byte[1]));
            Assert.Throws<ObjectDisposedException>(() => hasher.Reset());
            Assert.DoesNotThrow(hasher.Dispose);
        });
    }

    [Test]
    public void InvalidArgumentsAreRejected()
    {
        using var hasher = ManagedHasher.New();
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => ManagedHasher.NewKeyed(new byte[31]));
            Assert.Throws<ArgumentOutOfRangeException>(() => ManagedHasher.NewKeyed(new byte[33]));
            Assert.Throws<ArgumentNullException>(() => ManagedHasher.NewDeriveKey((string)null!));
            Assert.Throws<ArgumentOutOfRangeException>(() => hasher.Finalize(-1L, new byte[1]));
        });
    }

    private static void AssertManagedHashEqualsNative(ManagedHash actual, Hash expected, string message = null)
    {
        Assert.That(actual.AsSpan().SequenceEqual(expected.AsSpan()), Is.True, message);
    }

    private static byte[] CreateVectorInput(int length) => Enumerable.Range(0, length).Select(index => (byte)(index % 251)).ToArray();
}
