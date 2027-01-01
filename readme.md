# Blake3.NET [![managed](https://github.com/xoofx/Blake3.NET/actions/workflows/managed.yml/badge.svg)](https://github.com/xoofx/Blake3.NET/actions/workflows/managed.yml) [![native](https://github.com/xoofx/Blake3.NET/actions/workflows/native.yml/badge.svg)](https://github.com/xoofx/Blake3.NET/actions/workflows/native.yml) [![NuGet](https://img.shields.io/nuget/v/Blake3.svg)](https://www.nuget.org/packages/Blake3/) [![NuGet Native](https://img.shields.io/nuget/v/Blake3.Native.svg)](https://www.nuget.org/packages/Blake3.Native/)

<img align="right" width="160px" height="160px" src="img/logo.svg" alt="Blake3.NET logo">

Blake3.NET provides two fast, SIMD-accelerated implementations of the
[BLAKE3](https://github.com/BLAKE3-team/BLAKE3) cryptographic hash function: the fully managed
`Blake3` package and the native `Blake3.Native` package, which wraps the official Rust implementation.

> [!IMPORTANT]
> **Breaking change in 3.0:** In versions 2.x and earlier, the `Blake3` package uses the native Rust
> implementation. Starting with 3.0, `Blake3` is fully managed. To keep using the native implementation
> when upgrading, replace the `Blake3` package reference with `Blake3.Native`. Both packages retain the
> `Blake3` namespace and the same hashing method signatures. The managed `Hasher` is a class;
> the native `Hasher` is a struct that owns a native handle. Copying either does not clone its state.

> `Blake3.Native` bundles [BLAKE3 1.8.9](https://github.com/BLAKE3-team/BLAKE3/releases/tag/1.8.9), built with Rust 1.100.1.

## Features

- Compatible with .NET 8+, trimming, and NativeAOT.
- `Span`-friendly API with either a fully managed or native implementation.
- [Rust API comparison](doc/rust-api.md) for both .NET packages.
- CPU SIMD Hardware accelerated with dynamic CPU feature detection.
  - Multiple [platforms](#platforms) supported.
- Incremental update API via `Hasher`.
- Fully managed regular, keyed, derive-key, incremental, and XOF hashing in the `Blake3` package.
- Support for multi-threaded hashing via `Hasher.UpdateWithJoin` in both `Blake3` and `Blake3.Native`.

## Packages

Starting with version 3.0, choose one of the two packages. Both expose the same hashing API and type
names in the `Blake3` namespace, including `Blake3.Hasher`, `Blake3.Hash`, `Blake3HashAlgorithm`, and
`Blake3Stream`:

```console
dotnet add package Blake3
# or, to use the Rust implementation through native interop:
dotnet add package Blake3.Native
```

The `Blake3` package uses runtime-selected scalar and 128/256/512-bit SIMD code implemented
entirely in .NET and has no native library dependency. `Blake3.Native` uses the optimized Rust
implementation through native interop. Reference only one package because both define the same
fully qualified public type names.

## Usage

Hash a buffer directly:

```c#
var hash = Blake3.Hasher.Hash(Encoding.UTF8.GetBytes("BLAKE3"));
Console.WriteLine(hash);
// Prints f890484173e516bfd935ef3d22b912dc9738de38743993cfedf2c9473b3216a4
```

Use `Hash.Parse` or `Hash.TryParse` to read a 64-digit hexadecimal digest in either case.
`ToString()` and `TryFormat()` produce lowercase hex. Both packages use the built-in .NET
hex formatters on .NET 9 and later. To avoid a string allocation, write into a span:

```c#
Span<char> hex = stackalloc char[Blake3.Hash.Size * 2];
hash.TryFormat(hex, out int written);
var parsed = Blake3.Hash.Parse(hex[..written]);
```

Or use the disposable `Hasher` type for incremental updates:

```c#
using var hasher = Blake3.Hasher.New();
hasher.Update(Encoding.UTF8.GetBytes("BLAKE3"));
var hash = hasher.Finalize();
```

With either package, passing an empty span to `Update` or `UpdateWithJoin` leaves the hash
unchanged. `UpdateWithJoin` hashes large aligned subtrees in parallel and preserves the exact
incremental semantics of `Update`; smaller inputs stay on the serial path to avoid scheduling overhead.

Use `Clone()` to hash different suffixes without processing a shared prefix twice.
`BytesProcessed` includes the shared prefix and returns to zero on `Reset()`.

```c#
using var prefix = Blake3.Hasher.New();
prefix.Update("prefix:"u8);
using var branch = prefix.Clone();
prefix.Update("first"u8);
branch.Update("second"u8);
var first = prefix.Finalize();
var second = branch.Finalize();
```

Or seek in the output "stream" to any position:

```c#
using var hasher = Blake3.Hasher.New();
hasher.Update(Encoding.UTF8.GetBytes("BLAKE3"));
var hashAtPosition = new byte[1024];
hasher.Finalize(4242, hashAtPosition);
```

Hash a readable stream from its current position to EOF with `Hasher.Hash(stream)` or
`Hasher.HashAsync(stream, cancellationToken)`. Both leave the stream open. Pass
`ReadOnlySpan<byte>.Empty` explicitly when hashing an empty buffer rather than a stream.

```c#
await using var stream = File.OpenRead(path);
var digest = await Hasher.HashAsync(stream, cancellationToken);
```

To hash data as you read or write it, wrap the stream in `Blake3Stream`:

```c#
using var blake3Stream = new Blake3Stream(new MemoryStream());
blake3Stream.Write(Encoding.UTF8.GetBytes("BLAKE3"));
var hash = blake3Stream.ComputeHash();
```

Produce a message authentication code using a secret key of exactly `Hasher.KeySize` (32) bytes:

```c#
var tag = Hasher.HashKeyed(macKey, message);
```

For incremental or parallel input, use `Hasher.NewKeyed(macKey)` with `Update` or `UpdateWithJoin`.

Derive a subkey from key material using a fixed, globally unique context for each purpose.
Use `Hasher.NewDeriveKey(context)` instead for incremental key material.

```c#
const string context = "[application] [commit timestamp] [purpose]";
var derivedKey = Hasher.DeriveKey(context, inputKeyingMaterial);
byte[] subkey = derivedKey.AsSpan().ToArray();
```

## Platforms

The `Blake3.Native` package is supported on the following platforms:

- `win-x64`, `win-x86`, `win-arm64`
- `linux-x64`, `linux-arm64`, `linux-arm`, `linux-musl-x64`, `linux-musl-arm64`
- `osx-x64`, `osx-arm64`

The `Blake3` package has no native runtime dependency and can run on any platform supported by
.NET 8+. Hardware intrinsics are selected at runtime, with a scalar fallback when SIMD is unavailable.

## Benchmarks

These .NET 11 benchmarks compare the fully managed `Blake3` package with `Blake3.Native`,
which wraps the official Rust implementation. The tests ran on an AMD Ryzen 9 9950X
(x64, AVX-512) and an Apple M4 Pro (ARM64, NEON).

- **Small updates:** Hashing 64 B in 20 calls took 88 ns on x64 and 81 ns on ARM64,
  compared with 181 ns and 167 ns for the native wrapper. Managed allocation per hasher
  fell from 80 B to 64 B compared with 3.0.5.
- **One-shot hashing:** Managed `Hasher.Hash` had a lower mean at 7 of 11 input sizes on x64
  and 10 of 11 sizes on ARM64. Neither implementation allocated managed memory.
- **Parallel hashing:** At 10 MB, managed `Hasher.UpdateWithJoin` reached about **120 GB/s**
  on x64 and **30.7 GB/s** on ARM64, respectively 2.31× and 1.91× native parallel throughput.

See the [full benchmark methodology and results](doc/benchmarks.md) for the x64 and ARM64
environments, comparisons with other hash implementations, and explicit parallel measurements.

## How to Build?

You need to install the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0) or latest Visual Studio 2026. Then from the root folder:

```console
$ dotnet build src -c Release
```

In order to rebuild the native binaries, you need to run the build scripts from [lib/blake3_dotnet](lib/blake3_dotnet/readme.md)

## License

This software is released under the [BSD-Clause 2 license](https://opensource.org/licenses/BSD-2-Clause).

## Author

Alexandre Mutel aka [xoofx](https://xoofx.github.io).
