extern alias ManagedBlake3;

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ManagedHasher = ManagedBlake3::Blake3.Hasher;
using NUnit.Framework;

namespace Blake3.Tests;

public class StreamHashingTests
{
    [TestCase(0, 0)]
    [TestCase(13, 0)]
    [TestCase(0, 1)]
    [TestCase(13, 1024)]
    [TestCase(0, 1025)]
    [TestCase(13, 65536)]
    [TestCase(13, 2 * 65536 + 37)]
    public async Task HashesFromCurrentPositionToEnd(int offset, int length)
    {
        var input = new byte[offset + length];
        new Random(42).NextBytes(input);
        var expected = Hasher.Hash(input.AsSpan(offset)).ToString();
        using var stream = new MemoryStream(input, writable: false) { Position = offset };

        Check(ManagedHasher.Hash(stream).ToString());
        Check(Hasher.Hash(stream).ToString());
        Check((await ManagedHasher.HashAsync(stream)).ToString());
        Check((await Hasher.HashAsync(stream)).ToString());

        void Check(string actual)
        {
            Assert.That(actual, Is.EqualTo(expected));
            Assert.That(stream.CanRead, Is.True);
            Assert.That(stream.Position, Is.EqualTo(stream.Length));
            stream.Position = offset;
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task NonSeekableShortReadsMatchOneShotHash(bool native)
    {
        var input = HasherTests.BigData[..4097];
        var expected = Hasher.Hash(input).ToString();
        using var stream = new ShortReadStream(input);
        var hash = native ? Hasher.Hash(stream).ToString() : ManagedHasher.Hash(stream).ToString();
        Assert.That(hash, Is.EqualTo(expected));

        using var source = new CancellationTokenSource();
        using var asyncStream = new ShortReadStream(input);
        var asyncHash = native
            ? (await Hasher.HashAsync(asyncStream, source.Token)).ToString()
            : (await ManagedHasher.HashAsync(asyncStream, source.Token)).ToString();
        Assert.That(asyncHash, Is.EqualTo(expected));
        Assert.That(asyncStream.LastToken, Is.EqualTo(source.Token));
    }

    [Test]
    public void InvalidStreamsThrowSynchronously()
    {
        var closed = new MemoryStream();
        closed.Dispose();
        Check<ArgumentNullException>(null);
        Check<ArgumentException>(closed);

        static void Check<T>(Stream stream) where T : ArgumentException
        {
            var canceled = new CancellationToken(canceled: true);
            Assert.Throws<T>(() => ManagedHasher.Hash(stream));
            Assert.Throws<T>(() => Hasher.Hash(stream));
            Assert.Throws<T>(() => ManagedHasher.HashAsync(stream));
            Assert.Throws<T>(() => Hasher.HashAsync(stream));
            Assert.Throws<T>(() => ManagedHasher.HashAsync(stream, canceled));
            Assert.Throws<T>(() => Hasher.HashAsync(stream, canceled));
        }
    }

    [Test]
    public void PreCanceledTokenReturnsCanceledValueTaskWithoutReading()
    {
        using var stream = new MemoryStream(HasherTests.SimpleData, writable: false);
        var canceled = new CancellationToken(canceled: true);
        Assert.That(ManagedHasher.HashAsync(stream, canceled).IsCanceled, Is.True);
        Assert.That(Hasher.HashAsync(stream, canceled).IsCanceled, Is.True);
        Assert.That(stream.Position, Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CancellationDuringReadIsObservedEvenIfTheStreamIgnoresIt(bool native)
    {
        using var source = new CancellationTokenSource();
        using var stream = new ShortReadStream(HasherTests.SimpleData) { BeforeRead = source.Cancel };
        var exception = native
            ? Assert.CatchAsync<OperationCanceledException>(async () => await Hasher.HashAsync(stream, source.Token))
            : Assert.CatchAsync<OperationCanceledException>(async () => await ManagedHasher.HashAsync(stream, source.Token));
        Assert.That(exception.Result.CancellationToken, Is.EqualTo(source.Token));
        Assert.That(stream.CanRead, Is.True);
    }

    [Test]
    public void ReadFailuresPropagateAndLeaveStreamOpen()
    {
        using var stream = new ShortReadStream(HasherTests.SimpleData) { BeforeRead = () => throw new IOException() };
        Assert.Throws<IOException>(() => ManagedHasher.Hash(stream));
        Assert.Throws<IOException>(() => Hasher.Hash(stream));
        Assert.ThrowsAsync<IOException>(async () => await ManagedHasher.HashAsync(stream));
        Assert.ThrowsAsync<IOException>(async () => await Hasher.HashAsync(stream));
        Assert.That(stream.CanRead, Is.True);
    }

    private sealed class ShortReadStream(byte[] input) : Stream
    {
        private int _offset;
        private bool _disposed;

        public Action BeforeRead { get; init; }
        public CancellationToken LastToken { get; private set; }
        public override bool CanRead => !_disposed;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            BeforeRead?.Invoke();
            var count = Math.Min(37, Math.Min(input.Length - _offset, buffer.Length));
            input.AsSpan(_offset, count).CopyTo(buffer);
            _offset += count;
            return count;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            LastToken = cancellationToken;
            return Read(buffer.Span);
        }

        protected override void Dispose(bool disposing)
        {
            _disposed = true;
            base.Dispose(disposing);
        }

        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
