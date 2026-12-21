extern alias NativeBlake3;

using System;
using BenchmarkDotNet.Attributes;
using NativeHasher = NativeBlake3::Blake3.Hasher;

namespace Blake3.Benchmarks;

/// <summary>Measures one-shot authentication and key derivation on both implementations.</summary>
public class KeyedHashBenchmarks : Blake3BenchmarkBase
{
    private static ReadOnlySpan<byte> Key => "0123456789abcdef0123456789abcdef"u8;
    private const string Context = "Blake3.NET benchmarks 2026-12-21 subkey";

    [Params(64, 1025, 65536)]
    public override int N { get; set; }

    [Benchmark]
    public byte ManagedKeyed() => Hasher.HashKeyed(Key, Data).AsSpan()[0];

    [Benchmark]
    public byte NativeKeyed() => NativeHasher.HashKeyed(Key, Data).AsSpan()[0];

    [Benchmark]
    public byte ManagedDeriveKey() => Hasher.DeriveKey(Context, Data).AsSpan()[0];

    [Benchmark]
    public byte NativeDeriveKey() => NativeHasher.DeriveKey(Context, Data).AsSpan()[0];
}
