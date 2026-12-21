extern alias NativeBlake3;

using System.IO;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using NativeHasher = NativeBlake3::Blake3.Hasher;

namespace Blake3.Benchmarks;

/// <summary>Measures stream hashing with a reusable in-memory input and synchronously completing reads.</summary>
public class StreamHashingBenchmarks : Blake3BenchmarkBase
{
    private MemoryStream _stream;

    [Params(1024, 65536, 1048576)]
    public override int N { get; set; }

    [Benchmark(Baseline = true)]
    public byte Managed() => Hasher.Hash(Rewind()).AsSpan()[0];

    [Benchmark]
    public byte Native() => NativeHasher.Hash(Rewind()).AsSpan()[0];

    [Benchmark]
    public async ValueTask<byte> ManagedAsync() => (await Hasher.HashAsync(Rewind())).AsSpan()[0];

    [Benchmark]
    public async ValueTask<byte> NativeAsync() => (await NativeHasher.HashAsync(Rewind())).AsSpan()[0];

    [GlobalCleanup]
    public void Cleanup() => _stream?.Dispose();

    private MemoryStream Rewind()
    {
        _stream ??= new MemoryStream(Data, writable: false);
        _stream.Position = 0;
        return _stream;
    }
}
