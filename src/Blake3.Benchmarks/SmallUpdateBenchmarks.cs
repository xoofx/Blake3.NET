extern alias NativeBlake3;

using System;
using BenchmarkDotNet.Attributes;
using NativeHasher = NativeBlake3::Blake3.Hasher;

namespace Blake3.Benchmarks;

/// <summary>Hashes repeated groups of small fields, including construction and disposal.</summary>
public class SmallUpdateBenchmarks : Blake3BenchmarkBase
{
    [Params(64, 256, 1024)]
    public override int N { get; set; }

    [Benchmark(Baseline = true)]
    public byte Managed()
    {
        using var hasher = Hasher.New();
        var data = Data.AsSpan();
        while (!data.IsEmpty)
        {
            hasher.Update(data[..1]);
            hasher.Update(data[1..2]);
            hasher.Update(data[2..4]);
            hasher.Update(data[4..8]);
            hasher.Update(data[8..16]);
            data = data[16..];
        }
        return hasher.Finalize().AsSpan()[0];
    }

    [Benchmark]
    public byte Native()
    {
        using var hasher = NativeHasher.New();
        var data = Data.AsSpan();
        while (!data.IsEmpty)
        {
            hasher.Update(data[..1]);
            hasher.Update(data[1..2]);
            hasher.Update(data[2..4]);
            hasher.Update(data[4..8]);
            hasher.Update(data[8..16]);
            data = data[16..];
        }
        return hasher.Finalize().AsSpan()[0];
    }
}
