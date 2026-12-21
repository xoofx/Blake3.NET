extern alias NativeBlake3;

using BenchmarkDotNet.Attributes;
using NativeHasher = NativeBlake3::Blake3.Hasher;

namespace Blake3.Benchmarks;

/// <summary>Copies a precomputed prefix, checks its length and disposes the independent copy.</summary>
public class HasherCloneBenchmarks
{
    private Hasher _managed;
    private NativeHasher _native;

    [Params(64, 65536)]
    public int N { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var prefix = new byte[N];
        _managed = Hasher.New();
        _native = NativeHasher.New();
        _managed.Update(prefix);
        _native.Update(prefix);
    }

    [Benchmark(Baseline = true)]
    public ulong Managed()
    {
        using var clone = _managed.Clone();
        return clone.BytesProcessed;
    }

    [Benchmark]
    public ulong Native()
    {
        using var clone = _native.Clone();
        return clone.BytesProcessed;
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _managed.Dispose();
        _native.Dispose();
    }
}
