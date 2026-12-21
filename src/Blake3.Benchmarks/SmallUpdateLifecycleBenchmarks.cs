extern alias NativeBlake3;

using BenchmarkDotNet.Attributes;
using NativeHasher = NativeBlake3::Blake3.Hasher;

namespace Blake3.Benchmarks;

/// <summary>Measures a fresh incremental hasher below, at and above the first chunk boundary.</summary>
public class SmallUpdateLifecycleBenchmarks : Blake3BenchmarkBase
{
    [Params(0, 64, 1024, 1025, 65536)]
    public override int N { get; set; }

    [Benchmark(Baseline = true)]
    public byte Managed()
    {
        using var hasher = Hasher.New();
        if (Data.Length != 0)
        {
            hasher.Update(Data);
        }
        return hasher.Finalize().AsSpan()[0];
    }

    [Benchmark]
    public byte Native()
    {
        using var hasher = NativeHasher.New();
        if (Data.Length != 0)
        {
            hasher.Update(Data);
        }
        return hasher.Finalize().AsSpan()[0];
    }
}
