extern alias ManagedBlake3;

using System;
using System.Globalization;
using System.Linq;
using ManagedHasher = ManagedBlake3::Blake3.Hasher;
using NUnit.Framework;

namespace Blake3.Tests
{
    /// <summary>
    /// Tests for <see cref="Hash"/>
    /// </summary>
    public class HashTests : Blake3TestsBase
    {
        [Test]
        public unsafe void TestSize()
        {
            Assert.AreEqual(32, sizeof(Hash));
        }

        [Test]
        public void TestToString()
        {
            AssertTextAreEqual(new string('0', 64), new Hash().ToString());
        }

        [Test]
        public void ParseAcceptsUpperLowerAndMixedCase()
        {
            const string hex = HasherTests.SimpleExpected;
            var expected = Hasher.Hash(HasherTests.SimpleData);
            foreach (var text in new[] { hex, hex.ToUpperInvariant(), hex[..8].ToUpperInvariant() + hex[8..] })
            {
                var span = ("[" + text + "]").AsSpan(1, text.Length);
                Assert.AreEqual(expected, Hash.Parse(text));
                Assert.AreEqual(expected, Hash.Parse(span));
                Assert.IsTrue(Hash.TryParse(text, out var fromString));
                Assert.IsTrue(Hash.TryParse(span, out var fromSpan));
                Assert.AreEqual(expected, fromString);
                Assert.AreEqual(expected, fromSpan);
            }
        }

        [Test]
        public void ParseRejectsNull()
        {
            Assert.Throws<ArgumentNullException>(() => Hash.Parse(null));
            Assert.IsFalse(Hash.TryParse(null, out var result));
            Assert.AreEqual(default(Hash), result);
        }

        private static readonly string[] InvalidHashes =
        [
            string.Empty,
            HasherTests.SimpleExpected[..^1],
            HasherTests.SimpleExpected + "0",
            " " + HasherTests.SimpleExpected,
            "0x" + HasherTests.SimpleExpected[2..],
            "g" + HasherTests.SimpleExpected[1..],
            HasherTests.SimpleExpected[..^1] + "G",
            HasherTests.SimpleExpected[..^1] + " ",
            HasherTests.SimpleExpected[..^1] + "\0",
            HasherTests.SimpleExpected[..^1] + "\uff46",
        ];

        [TestCaseSource(nameof(InvalidHashes))]
        public void ParseRejectsInvalidHex(string text)
        {
            Assert.Throws<FormatException>(() => Hash.Parse(text));
            Assert.Throws<FormatException>(() => Hash.Parse(text.AsSpan()));
            Assert.IsFalse(Hash.TryParse(text, out var fromString));
            Assert.IsFalse(Hash.TryParse(text.AsSpan(), out var fromSpan));
            Assert.AreEqual(default(Hash), fromString);
            Assert.AreEqual(default(Hash), fromSpan);
        }

        [TestCase(0)]
        [TestCase(63)]
        public void TryFormatLeavesShortBuffersUntouched(int length)
        {
            var hash = Hasher.Hash(HasherTests.SimpleData);
            Span<char> destination = stackalloc char[length];
            destination.Fill('!');
            Assert.IsFalse(hash.TryFormat(destination, out var written));
            Assert.AreEqual(0, written);
            Assert.IsFalse(destination.ContainsAnyExcept('!'));
        }

        [Test]
        public void TryFormatWritesOnlyLowercaseHex()
        {
            var hash = Hasher.Hash(HasherTests.SimpleData);
            Span<char> destination = stackalloc char[66];
            destination.Fill('!');
            Assert.IsTrue(hash.TryFormat(destination[1..], out var written));
            Assert.AreEqual(64, written);
            Assert.AreEqual("!" + HasherTests.SimpleExpected + "!", destination.ToString());
        }

        [TestCase(64)]
        [TestCase(128)]
        public void TextInterfacesRoundTripManagedAndNativeHashes(int length)
        {
            AssertRoundTrip(ManagedHasher.Hash(HasherTests.SimpleData));
            AssertRoundTrip(Hasher.Hash(HasherTests.SimpleData));

            void AssertRoundTrip<T>(T hash) where T : ISpanParsable<T>, ISpanFormattable
            {
                var provider = CultureInfo.InvariantCulture;
                var text = hash.ToString("G", provider);
                Assert.AreEqual(HasherTests.SimpleExpected, text);
                Span<char> buffer = stackalloc char[length];
                buffer.Fill('!');
                Assert.IsFalse(hash.TryFormat(buffer[..63], out var written, "G", provider));
                Assert.AreEqual(0, written);
                Assert.IsFalse(buffer.ContainsAnyExcept('!'));

                Assert.IsTrue(hash.TryFormat(buffer, out written, "G", provider));
                Assert.AreEqual(text.Length, written);
                Assert.IsFalse(buffer[written..].ContainsAnyExcept('!'));
                buffer = buffer[..written];
                Assert.AreEqual(text, buffer.ToString());

                Assert.AreEqual(hash, T.Parse(text, provider));
                Assert.AreEqual(hash, T.Parse(buffer, provider));
                Assert.IsTrue(T.TryParse(text, provider, out var fromString));
                Assert.IsTrue(T.TryParse(buffer, provider, out var fromSpan));
                Assert.AreEqual(hash, fromString);
                Assert.AreEqual(hash, fromSpan);
            }
        }

        [Test]
        public void TestFromBytes()
        {
            AssertTextAreEqual("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f", Hash.FromBytes(Enumerable.Range(0, 32).Select(x => (byte)x).ToArray()).ToString());
        }

        [Test]
        public void TestEqual()
        {
            var hash1 = Hash.FromBytes(Enumerable.Range(0, 32).Select(x => (byte) x).ToArray());
            var hash2 = Hash.FromBytes(Enumerable.Range(0, 32).Select(x => (byte)x).ToArray());
            Assert.AreEqual(hash1, hash2);

            var hash3 = Hash.FromBytes(Enumerable.Range(1, 32).Select(x => (byte)x).ToArray());
            Assert.AreNotEqual(hash1, hash3);
        }

        [Test]
        public unsafe void TestHashCode()
        {
            var hash1 = Hash.FromBytes(Enumerable.Range(0, 32).Select(x => (byte)x).ToArray());
            Assert.AreEqual(-1229248544, hash1.GetHashCode());
            Assert.AreEqual(0, new Hash().GetHashCode());
        }
    }
}