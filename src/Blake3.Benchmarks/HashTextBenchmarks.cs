using System;
using BenchmarkDotNet.Attributes;

namespace Blake3.Benchmarks;

/// <summary>Measures the shared hash text APIs without timing the hash computation.</summary>
public class HashTextBenchmarks
{
    private readonly char[] _destination = new char[Hash.Size * 2];
    private Hash _hash;
    private string _text;

    [GlobalSetup]
    public void Setup()
    {
        _hash = Hasher.Hash("BLAKE3"u8);
        _text = _hash.ToString();
    }

    [Benchmark]
    public string HashToString() => _hash.ToString();

    [Benchmark]
    public bool TryFormat() => _hash.TryFormat(_destination, out _);

    [Benchmark]
    public byte ParseString() => Hash.Parse(_text).AsSpan()[0];

    [Benchmark]
    public byte TryParseSpan()
    {
        Hash.TryParse(_text.AsSpan(), out var hash);
        return hash.AsSpan()[0];
    }
}
