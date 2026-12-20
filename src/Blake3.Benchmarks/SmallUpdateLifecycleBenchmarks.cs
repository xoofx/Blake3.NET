using BenchmarkDotNet.Attributes;

namespace Blake3.Benchmarks;

/// <summary>Measures a fresh incremental hasher below, at and above the first chunk boundary.</summary>
public class SmallUpdateLifecycleBenchmarks : Blake3BenchmarkBase
{
    [Params(0, 64, 1024, 1025, 65536)]
    public override int N { get; set; }

    [Benchmark]
    public byte Managed()
    {
        using var hasher = Hasher.New();
        hasher.Update(Data);
        return hasher.Finalize().AsSpan()[0];
    }
}
