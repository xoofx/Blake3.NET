# Benchmarks

[Back to the main README](../readme.md)

These benchmarks use [BenchmarkDotNet](https://github.com/dotnet/BenchmarkDotNet/) with fixed,
randomly generated input data. They cover four focused comparisons:

- Incremental hashing with `SmallUpdateBenchmarks` compares keyed and unkeyed managed and native hashers over
  64, 256 and 1024 bytes. Each 16-byte group is written in five calls (1, 1, 2, 4 and 8 bytes).
  Each operation includes creating, finalizing and disposing one hasher.
  `SmallUpdateLifecycleBenchmarks` measures the same lifecycle with one managed update
  at 0, 64, 1024, 1025 and 65536 bytes to isolate the cost of crossing the first chunk boundary.
- Serial one-shot hashing with this repository's fully managed `Blake3` package and the
  `Blake3.Native` wrapper around the SIMD-optimized official Rust implementation, measured on x64
  and ARM64 on .NET 11.
- Explicit parallel hashing with `Hasher.UpdateWithJoin` from `Blake3` and `Blake3.Native`, measured
  on x64 and ARM64 on .NET 11 for inputs from 512 KiB to 10 MB.
- One-shot hashing with `Blake3` and other .NET hash implementations, measured on x64 on .NET 10:
  [`Blake3.Managed`](https://www.nuget.org/packages/Blake3.Managed/) 1.2.1 (shown as
  `Blake3 managed (ext)`), [Blake2Fast](https://github.com/saucecontrol/Blake2Fast), and
  `System.Security.Cryptography.SHA256`.

`Blake3.Managed` is an independently maintained package, not a previous or alternate package name
for this repository's managed implementation. Its one-shot `Hasher.Hash` API may use internal
parallelism for large inputs, so those large-input results are not a serial-to-serial comparison.

> **Highlights**
>
> - The fully managed `Blake3` package matches or exceeds the native Rust implementation without
>   shipping or loading a native library.
> - On x64 (AMD Ryzen 9 9950X, AVX-512), serial `Blake3` **matches or beats `Blake3.Native`** from
>   4 bytes through 1 MB (**1.00× to 1.34× faster**, ~13.0–13.5 GB/s on 64 KiB–1 MB) and is within
>   **0.9%** of native at 10 MB (`785.7 µs` vs `778.9 µs`).
> - On ARM64 (Apple M4 Pro, NEON), serial `Blake3` **beats `Blake3.Native` at every measured size**
>   from 4 bytes through 10 MB, ranging from **1.03× to 1.23× faster** on 4 B–10 KB and
>   **1.46× to 1.51× faster** on 64 KiB–10 MB (~3.96 GB/s via 8-way interleaved NEON).
> - Explicit parallel hashing (`Hasher.UpdateWithJoin`) delivers substantial multi-core scaling and
>   outperforms `Blake3.Native` parallel in these runs: at 10 MB, managed `UpdateWithJoin` reaches
>   `81.9 µs` (~122 GB/s, **9.6× faster** than serial `Blake3` and **2.14× faster** than native
>   parallel) on x64, and `323.7 µs` (~30.9 GB/s, **7.8× faster** than serial `Blake3` and
>   **1.84× faster** than native parallel) on ARM64.
> - The serial `Blake3` and `Blake3.Native` measurements complete without managed allocations.
>
> Benchmark results depend on the CPU, available cores, runtime, and input shape. In particular,
> parallel crossover points can vary and should be measured with representative application data.

The tables are BenchmarkDotNet `ShortRun` results (three warmup and three measurement iterations),
so small differences should be treated as indicative rather than absolute.

## Serial: `Blake3` vs `Blake3.Native` (`Hasher.Hash`)

### AMD Ryzen 9 9950X (x64)

```
BenchmarkDotNet v0.16.0-preview.2, Windows 11 (10.0.26300.10251)
AMD Ryzen 9 9950X 4.29GHz, 1 CPU, 32 logical and 16 physical cores
.NET SDK 11.0.101
  [Host]   : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
  ShortRun : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  IterationCount=3  LaunchCount=1 WarmupCount=3
```

| Method           | N        | Mean          | Error          | StdDev        | Ratio | RatioSD | Code Size | Allocated | Alloc Ratio |
|----------------- |--------- |--------------:|---------------:|--------------:|------:|--------:|----------:|----------:|------------:|
| 'Blake3 default' | 4        |      71.28 ns |      32.927 ns |      1.805 ns |  1.00 |    0.00 |   2,267 B |         - |          NA |
| 'Blake3 native'  | 4        |      77.31 ns |       9.924 ns |      0.544 ns |  1.08 |    0.02 |     376 B |         - |          NA |
|                  |          |               |                |               |       |         |           |           |             |
| 'Blake3 default' | 100      |     108.26 ns |       0.467 ns |      0.026 ns |  1.00 |    0.00 |   2,245 B |         - |          NA |
| 'Blake3 native'  | 100      |     139.08 ns |       5.220 ns |      0.286 ns |  1.28 |    0.00 |     376 B |         - |          NA |
|                  |          |               |                |               |       |         |           |           |             |
| 'Blake3 default' | 1000     |     953.37 ns |     139.008 ns |      7.620 ns |  1.00 |    0.00 |   2,252 B |         - |          NA |
| 'Blake3 native'  | 1000     |   1,014.80 ns |     316.857 ns |     17.368 ns |  1.06 |    0.02 |     376 B |         - |          NA |
|                  |          |               |                |               |       |         |           |           |             |
| 'Blake3 default' | 10000    |   2,339.31 ns |     109.795 ns |      6.018 ns |  1.00 |    0.00 |  24,560 B |         - |          NA |
| 'Blake3 native'  | 10000    |   3,125.66 ns |     530.488 ns |     29.078 ns |  1.34 |    0.01 |     375 B |         - |          NA |
|                  |          |               |                |               |       |         |           |           |             |
| 'Blake3 default' | 65536    |   4,987.95 ns |     172.950 ns |      9.480 ns |  1.00 |    0.00 |  28,595 B |         - |          NA |
| 'Blake3 native'  | 65536    |   4,990.96 ns |      90.334 ns |      4.952 ns |  1.00 |    0.00 |     375 B |         - |          NA |
|                  |          |               |                |               |       |         |           |           |             |
| 'Blake3 default' | 100000   |   9,118.91 ns |     738.902 ns |     40.502 ns |  1.00 |    0.00 |  31,042 B |         - |          NA |
| 'Blake3 native'  | 100000   |   9,329.51 ns |   1,204.755 ns |     66.037 ns |  1.02 |    0.01 |     375 B |         - |          NA |
|                  |          |               |                |               |       |         |           |           |             |
| 'Blake3 default' | 131072   |   9,787.15 ns |   1,140.658 ns |     62.523 ns |  1.00 |    0.00 |  28,595 B |         - |          NA |
| 'Blake3 native'  | 131072   |   9,842.86 ns |   1,207.688 ns |     66.197 ns |  1.01 |    0.01 |     375 B |         - |          NA |
|                  |          |               |                |               |       |         |           |           |             |
| 'Blake3 default' | 262144   |  19,724.19 ns |     341.390 ns |     18.713 ns |  1.00 |    0.00 |  28,595 B |         - |          NA |
| 'Blake3 native'  | 262144   |  19,764.63 ns |     443.110 ns |     24.288 ns |  1.00 |    0.00 |     375 B |         - |          NA |
|                  |          |               |                |               |       |         |           |           |             |
| 'Blake3 default' | 524288   |  38,745.98 ns |   1,448.417 ns |     79.393 ns |  1.00 |    0.00 |  28,595 B |         - |          NA |
| 'Blake3 native'  | 524288   |  38,957.40 ns |   5,451.071 ns |    298.792 ns |  1.01 |    0.01 |     375 B |         - |          NA |
|                  |          |               |                |               |       |         |           |           |             |
| 'Blake3 default' | 1000000  |  76,694.58 ns |  23,020.396 ns |  1,261.826 ns |  1.00 |    0.00 |  30,746 B |         - |          NA |
| 'Blake3 native'  | 1000000  |  78,131.00 ns |   4,989.662 ns |    273.500 ns |  1.02 |    0.01 |     375 B |         - |          NA |
|                  |          |               |                |               |       |         |           |           |             |
| 'Blake3 default' | 10000000 | 785,744.76 ns | 509,080.221 ns | 27,904.405 ns |  1.00 |    0.00 |  37,101 B |         - |          NA |
| 'Blake3 native'  | 10000000 | 778,895.38 ns | 384,246.116 ns | 21,061.826 ns |  0.99 |    0.04 |     375 B |         - |          NA |

### Apple M4 Pro (ARM64)

```
BenchmarkDotNet v0.16.0-preview.2, macOS 27.2.1 (26B131) [Darwin 27.2.0]
Apple M4 Pro, 1 CPU, 14 logical and 14 physical cores
.NET SDK 11.0.100
  [Host]   : .NET 11.0.0 (11.0.0, 11.0.26.53018), Arm64 RyuJIT armv8.0-a
  ShortRun : .NET 11.0.0 (11.0.0, 11.0.26.53018), Arm64 RyuJIT armv8.0-a

Job=ShortRun  IterationCount=3  LaunchCount=1 WarmupCount=3
```

| Method           | N        | Mean            | Error         | StdDev       | Ratio | Allocated | Alloc Ratio |
|----------------- |--------- |----------------:|--------------:|-------------:|------:|----------:|------------:|
| 'Blake3 default' | 4        |        41.95 ns |      0.406 ns |     0.022 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 4        |        51.62 ns |      0.125 ns |     0.007 ns |  1.23 |         - |          NA |
|                  |          |                 |               |              |       |           |             |
| 'Blake3 default' | 100      |        82.67 ns |      2.145 ns |     0.118 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 100      |        92.18 ns |      0.581 ns |     0.032 ns |  1.11 |         - |          NA |
|                  |          |                 |               |              |       |           |             |
| 'Blake3 default' | 1000     |       677.09 ns |    149.152 ns |     8.176 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 1000     |       699.56 ns |     49.495 ns |     2.713 ns |  1.03 |         - |          NA |
|                  |          |                 |               |              |       |           |             |
| 'Blake3 default' | 10000    |     3,753.94 ns |      9.363 ns |     0.513 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 10000    |     4,494.94 ns |     60.607 ns |     3.322 ns |  1.20 |         - |          NA |
|                  |          |                 |               |              |       |           |             |
| 'Blake3 default' | 65536    |    17,135.80 ns |     69.923 ns |     3.833 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 65536    |    24,990.99 ns |    173.329 ns |     9.501 ns |  1.46 |         - |          NA |
|                  |          |                 |               |              |       |           |             |
| 'Blake3 default' | 100000   |    26,586.25 ns |    188.434 ns |    10.329 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 100000   |    38,760.41 ns |     95.935 ns |     5.259 ns |  1.46 |         - |          NA |
|                  |          |                 |               |              |       |           |             |
| 'Blake3 default' | 131072   |    33,519.98 ns |    274.059 ns |    15.022 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 131072   |    49,922.09 ns |    322.257 ns |    17.664 ns |  1.49 |         - |          NA |
|                  |          |                 |               |              |       |           |             |
| 'Blake3 default' | 262144   |    66,022.36 ns |  4,129.670 ns |   226.361 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 262144   |    99,894.36 ns |  1,083.734 ns |    59.403 ns |  1.51 |         - |          NA |
|                  |          |                 |               |              |       |           |             |
| 'Blake3 default' | 524288   |   131,968.37 ns |  6,951.715 ns |   381.047 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 524288   |   199,669.58 ns |    368.131 ns |    20.179 ns |  1.51 |         - |          NA |
|                  |          |                 |               |              |       |           |             |
| 'Blake3 default' | 1000000  |   252,728.64 ns |  4,046.208 ns |   221.786 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 1000000  |   381,164.90 ns |  2,894.806 ns |   158.674 ns |  1.51 |         - |          NA |
|                  |          |                 |               |              |       |           |             |
| 'Blake3 default' | 10000000 | 2,523,484.70 ns | 43,236.037 ns | 2,369.913 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 10000000 | 3,807,741.70 ns |  5,198.013 ns |   284.921 ns |  1.51 |         - |          NA |


## One-shot: other hash implementations (AMD Ryzen 9 9950X, x64)


```
BenchmarkDotNet v0.15.8, Windows 11 (10.0.26200.8655/25H2/2025Update/HudsonValley2)
AMD Ryzen 9 9950X 4.30GHz, 1 CPU, 32 logical and 16 physical cores
.NET SDK 10.0.302
  [Host]   : .NET 10.0.10 (10.0.10, 10.0.1026.32716), X64 RyuJIT x86-64-v4
  ShortRun : .NET 10.0.10 (10.0.10, 10.0.1026.32716), X64 RyuJIT x86-64-v4

Job=ShortRun  IterationCount=3  LaunchCount=1 WarmupCount=3
```

| Method                 | N        | Mean            | Error         | StdDev       | Ratio | RatioSD | Gen0   | Code Size | Allocated | Alloc Ratio |
|----------------------- |--------- |----------------:|--------------:|-------------:|------:|--------:|-------:|----------:|----------:|------------:|
| 'Blake3 default'       | 4        |        82.42 ns |     11.776 ns |     0.645 ns |  1.00 |    0.01 |      - |   3,218 B |         - |          NA |
| 'Blake3 managed (ext)' | 4        |        86.94 ns |      0.212 ns |     0.012 ns |  1.05 |    0.01 |      - |   3,745 B |         - |          NA |
| Blake2Fast             | 4        |       133.42 ns |      0.486 ns |     0.027 ns |  1.62 |    0.01 | 0.0052 |   5,453 B |      88 B |          NA |
| SHA256                 | 4        |       103.44 ns |      4.587 ns |     0.251 ns |  1.25 |    0.01 |      - |     342 B |         - |          NA |
|                        |          |                 |               |              |       |         |        |           |           |             |
| 'Blake3 default'       | 100      |       123.47 ns |      1.800 ns |     0.099 ns |  1.00 |    0.00 |      - |   3,211 B |         - |          NA |
| 'Blake3 managed (ext)' | 100      |       150.45 ns |      1.767 ns |     0.097 ns |  1.22 |    0.00 |      - |   3,992 B |         - |          NA |
| Blake2Fast             | 100      |       134.52 ns |     10.890 ns |     0.597 ns |  1.09 |    0.00 | 0.0052 |   5,450 B |      88 B |          NA |
| SHA256                 | 100      |       126.18 ns |      5.356 ns |     0.294 ns |  1.02 |    0.00 |      - |     342 B |         - |          NA |
|                        |          |                 |               |              |       |         |        |           |           |             |
| 'Blake3 default'       | 1000     |     1,115.35 ns |      3.225 ns |     0.177 ns |  1.00 |    0.00 |      - |   3,211 B |         - |          NA |
| 'Blake3 managed (ext)' | 1000     |     1,053.13 ns |     15.556 ns |     0.853 ns |  0.94 |    0.00 |      - |   3,992 B |         - |          NA |
| Blake2Fast             | 1000     |       949.12 ns |      4.116 ns |     0.226 ns |  0.85 |    0.00 | 0.0048 |   5,546 B |      88 B |          NA |
| SHA256                 | 1000     |       444.94 ns |      8.808 ns |     0.483 ns |  0.40 |    0.00 |      - |     342 B |         - |          NA |
|                        |          |                 |               |              |       |         |        |           |           |             |
| 'Blake3 default'       | 10000    |     3,606.93 ns |     20.725 ns |     1.136 ns |  1.00 |    0.00 |      - |   7,354 B |         - |          NA |
| 'Blake3 managed (ext)' | 10000    |     3,834.32 ns |     66.911 ns |     3.668 ns |  1.06 |    0.00 |      - |  18,213 B |      56 B |          NA |
| Blake2Fast             | 10000    |     9,242.27 ns |    247.965 ns |    13.592 ns |  2.56 |    0.00 |      - |   5,549 B |      88 B |          NA |
| SHA256                 | 10000    |     3,673.16 ns |    141.781 ns |     7.771 ns |  1.02 |    0.00 |      - |     342 B |         - |          NA |
|                        |          |                 |               |              |       |         |        |           |           |             |
| 'Blake3 default'       | 65536    |     6,025.40 ns |    267.785 ns |    14.678 ns |  1.00 |    0.00 |      - |   8,169 B |         - |          NA |
| 'Blake3 managed (ext)' | 65536    |    14,552.86 ns |    262.955 ns |    14.413 ns |  2.42 |    0.01 |      - |  18,114 B |      56 B |          NA |
| Blake2Fast             | 65536    |    59,733.70 ns |     80.460 ns |     4.410 ns |  9.91 |    0.02 |      - |   5,827 B |      88 B |          NA |
| SHA256                 | 65536    |    23,581.89 ns |    748.634 ns |    41.035 ns |  3.91 |    0.01 |      - |     342 B |         - |          NA |
|                        |          |                 |               |              |       |         |        |           |           |             |
| 'Blake3 default'       | 100000   |    10,907.97 ns |    582.644 ns |    31.937 ns |  1.00 |    0.00 |      - |   8,456 B |         - |          NA |
| 'Blake3 managed (ext)' | 100000   |    14,958.62 ns |    235.925 ns |    12.932 ns |  1.37 |    0.00 | 0.1221 |  30,276 B |    2231 B |          NA |
| Blake2Fast             | 100000   |    91,314.10 ns |  3,061.176 ns |   167.793 ns |  8.37 |    0.03 |      - |   5,549 B |      88 B |          NA |
| SHA256                 | 100000   |    35,867.08 ns |  1,181.185 ns |    64.745 ns |  3.29 |    0.01 |      - |     342 B |         - |          NA |
|                        |          |                 |               |              |       |         |        |           |           |             |
| 'Blake3 default'       | 131072   |    11,538.65 ns |     34.346 ns |     1.883 ns |  1.00 |    0.00 |      - |   8,155 B |         - |          NA |
| 'Blake3 managed (ext)' | 131072   |    17,473.52 ns |    625.486 ns |    34.285 ns |  1.51 |    0.00 | 0.1221 |  30,044 B |    2508 B |          NA |
| Blake2Fast             | 131072   |   119,413.87 ns |    413.862 ns |    22.685 ns | 10.35 |    0.00 |      - |   5,827 B |      88 B |          NA |
| SHA256                 | 131072   |    46,945.24 ns |    559.570 ns |    30.672 ns |  4.07 |    0.00 |      - |     342 B |         - |          NA |
|                        |          |                 |               |              |       |         |        |           |           |             |
| 'Blake3 default'       | 262144   |    23,386.06 ns |    544.747 ns |    29.859 ns |  1.00 |    0.00 |      - |   8,155 B |         - |          NA |
| 'Blake3 managed (ext)' | 262144   |    18,825.93 ns |    745.672 ns |    40.873 ns |  0.81 |    0.00 | 0.1526 |  30,020 B |    2858 B |          NA |
| Blake2Fast             | 262144   |   239,922.34 ns |  2,700.268 ns |   148.011 ns | 10.26 |    0.01 |      - |   5,826 B |      88 B |          NA |
| SHA256                 | 262144   |    93,802.67 ns |    257.119 ns |    14.094 ns |  4.01 |    0.00 |      - |     342 B |         - |          NA |
|                        |          |                 |               |              |       |         |        |           |           |             |
| 'Blake3 default'       | 524288   |    46,882.88 ns |  3,506.974 ns |   192.229 ns |  1.00 |    0.01 |      - |   8,155 B |         - |          NA |
| 'Blake3 managed (ext)' | 524288   |    27,097.21 ns |    941.849 ns |    51.626 ns |  0.58 |    0.00 | 0.2136 |  30,033 B |    3699 B |          NA |
| Blake2Fast             | 524288   |   480,848.50 ns | 48,825.934 ns | 2,676.314 ns | 10.26 |    0.06 |      - |   5,823 B |      88 B |          NA |
| SHA256                 | 524288   |   190,418.43 ns | 44,029.824 ns | 2,413.423 ns |  4.06 |    0.05 |      - |     342 B |         - |          NA |
|                        |          |                 |               |              |       |         |        |           |           |             |
| 'Blake3 default'       | 1000000  |    91,670.84 ns | 31,592.943 ns | 1,731.716 ns |  1.00 |    0.02 |      - |   8,485 B |         - |          NA |
| 'Blake3 managed (ext)' | 1000000  |    35,480.01 ns | 64,008.083 ns | 3,508.499 ns |  0.39 |    0.03 | 0.2441 |  29,502 B |    4253 B |          NA |
| Blake2Fast             | 1000000  |   913,685.16 ns | 30,384.972 ns | 1,665.503 ns |  9.97 |    0.16 |      - |   5,539 B |      88 B |          NA |
| SHA256                 | 1000000  |   358,664.79 ns | 10,127.695 ns |   555.133 ns |  3.91 |    0.06 |      - |     342 B |         - |          NA |
|                        |          |                 |               |              |       |         |        |           |           |             |
| 'Blake3 default'       | 10000000 |   925,091.31 ns | 71,865.863 ns | 3,939.210 ns |  1.00 |    0.01 |      - |   8,441 B |         - |          NA |
| 'Blake3 managed (ext)' | 10000000 |   221,220.17 ns |  6,563.852 ns |   359.787 ns |  0.24 |    0.00 | 0.2441 |  37,399 B |    7923 B |          NA |
| Blake2Fast             | 10000000 | 9,159,290.62 ns | 32,710.881 ns | 1,792.994 ns |  9.90 |    0.04 |      - |   5,823 B |      88 B |          NA |
| SHA256                 | 10000000 | 3,576,552.21 ns | 10,767.420 ns |   590.199 ns |  3.87 |    0.01 |      - |     342 B |         - |          NA |


## Explicit parallel hashing (`Hasher.UpdateWithJoin`)

### AMD Ryzen 9 9950X (x64)

```
BenchmarkDotNet v0.16.0-preview.2, Windows 11 (10.0.26300.10251)
AMD Ryzen 9 9950X 4.29GHz, 1 CPU, 32 logical and 16 physical cores
.NET SDK 11.0.101
  [Host]   : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4
  ShortRun : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  IterationCount=3  LaunchCount=1 WarmupCount=3
```

| Method                   | N        | Mean      | Error      | StdDev    | Ratio | RatioSD | Gen0   | Code Size | Allocated | Alloc Ratio |
|------------------------- |--------- |----------:|-----------:|----------:|------:|--------:|-------:|----------:|----------:|------------:|
| 'Blake3 parallel'        | 524288   |  16.39 us |   9.131 us |  0.500 us |  1.00 |    0.00 | 0.1526 |  74,092 B |    2879 B |        1.00 |
| 'Blake3 native parallel' | 524288   |  28.56 us |  61.743 us |  3.384 us |  1.74 |    0.18 |      - |     451 B |         - |        0.00 |
|                          |          |           |            |           |       |         |        |           |           |             |
| 'Blake3 parallel'        | 1000000  |  18.81 us |   8.582 us |  0.470 us |  1.00 |    0.00 | 0.2747 |  59,868 B |    4587 B |        1.00 |
| 'Blake3 native parallel' | 1000000  | 209.34 us | 346.163 us | 18.974 us | 11.13 |    0.91 |      - |     451 B |         - |        0.00 |
|                          |          |           |            |           |       |         |        |           |           |             |
| 'Blake3 parallel'        | 10000000 |  81.86 us | 115.587 us |  6.336 us |  1.00 |    0.00 | 0.3662 |  72,630 B |    7989 B |        1.00 |
| 'Blake3 native parallel' | 10000000 | 174.80 us | 511.728 us | 28.050 us |  2.14 |    0.33 |      - |     451 B |         - |        0.00 |

### Apple M4 Pro (ARM64)

```
BenchmarkDotNet v0.16.0-preview.2, macOS 27.2.1 (26B131) [Darwin 27.2.0]
Apple M4 Pro, 1 CPU, 14 logical and 14 physical cores
.NET SDK 11.0.100
  [Host]   : .NET 11.0.0 (11.0.0, 11.0.26.53018), Arm64 RyuJIT armv8.0-a
  ShortRun : .NET 11.0.0 (11.0.0, 11.0.26.53018), Arm64 RyuJIT armv8.0-a

Job=ShortRun  IterationCount=3  LaunchCount=1 WarmupCount=3
```

| Method                   | N        | Mean      | Error     | StdDev   | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------- |--------- |----------:|----------:|---------:|------:|--------:|-------:|----------:|------------:|
| 'Blake3 parallel'        | 524288   |  37.65 us |  0.441 us | 0.024 us |  1.00 |    0.00 | 0.3662 |    3071 B |        1.00 |
| 'Blake3 native parallel' | 524288   |  70.22 us |  2.319 us | 0.127 us |  1.86 |    0.00 |      - |         - |        0.00 |
|                          |          |           |           |          |       |         |        |           |             |
| 'Blake3 parallel'        | 1000000  |  57.24 us |  1.024 us | 0.056 us |  1.00 |    0.00 | 0.5493 |    4552 B |        1.00 |
| 'Blake3 native parallel' | 1000000  | 248.56 us | 23.010 us | 1.261 us |  4.34 |    0.02 |      - |         - |        0.00 |
|                          |          |           |           |          |       |         |        |           |             |
| 'Blake3 parallel'        | 10000000 | 323.70 us |  8.949 us | 0.491 us |  1.00 |    0.00 | 0.4883 |    4589 B |        1.00 |
| 'Blake3 native parallel' | 10000000 | 595.80 us | 37.138 us | 2.036 us |  1.84 |    0.01 |      - |         - |        0.00 |

