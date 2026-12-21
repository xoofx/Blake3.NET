# Benchmarks

[Back to the main README](../readme.md)

> **Highlights**
>
> - For 20 to 320 small `Hasher.Update` calls, the managed fast path reduced total hashing time
>   by **43–58% on x64** and **37–53% on ARM64**. Each operation still allocated 80 B.
> - For one-shot hashing, managed `Blake3` had a lower mean than `Blake3.Native` at 10 of 11
>   sizes on x64 and all 11 sizes on ARM64. Neither implementation allocated managed memory.
> - At 10 MB, managed `Hasher.UpdateWithJoin` reached **130 GB/s on x64** and **31.4 GB/s on
>   ARM64**, about 9.7× and 8.4× the respective serial throughput.

## Method and environments

These results use the code merged in [#40](https://github.com/xoofx/Blake3.NET/pull/40)
(`050d5d3`). [BenchmarkDotNet](https://github.com/dotnet/BenchmarkDotNet/) 0.16.0-preview.2
ran each case in Release mode with one launch, three warmup iterations and three measurement
iterations (`ShortRun`). The input bytes come from a fixed random seed.

| CPU | Cores / threads | OS | .NET SDK | Runtime |
|---|---:|---|---|---|
| AMD Ryzen 9 9950X (x64, AVX-512) | 16 / 32 | Windows 11 (10.0.26300.10251) | 11.0.101 | .NET 11.0.1 |
| Apple M4 Pro (ARM64, NEON) | 14 / 14 | macOS 27.2.1 (26B131) | 11.0.100 | .NET 11.0.0 |

To reproduce the full suite, run this from the repository root:

```sh
cd src/Blake3.Benchmarks
dotnet run -c Release -- --filter '*'
```

In the BenchmarkDotNet tables, `N` is the input size in bytes. `Ratio` compares elapsed time
with the first method at the same size, so a ratio above 1 means the method took longer.
`Allocated` counts managed allocations only. Small differences in a short run may not repeat.

## Incremental hashing (`Hasher.Update`)

`SmallUpdateBenchmarks` writes each 16-byte group in five calls (1, 1, 2, 4 and 8 bytes).
Each operation includes creating, finalizing and disposing one hasher. The suite now runs
both keyed and unkeyed cases. The published results below are for unkeyed hashing.

`SmallUpdateLifecycleBenchmarks` compares managed and native hashers with a single update
of 64, 1024, 1025 or 65536 bytes. The empty case skips the update to isolate the cost of
creating, finalizing and disposing the hasher.

The comparison below uses the same benchmark before (`04309da`) and after (`21a78f3`) the managed fast path for
writes that fit in the current block. The reduction is in mean time for the whole operation.

| Input | Calls | x64 before | x64 after | Reduction | ARM64 before | ARM64 after | Reduction |
|------:|------:|-----------:|----------:|----------:|-------------:|------------:|----------:|
| 64 B | 20 | 253.4 ns | 145.1 ns | 42.7% | 217.1 ns | 136.7 ns | 37.0% |
| 256 B | 80 | 857.7 ns | 383.6 ns | 55.3% | 664.5 ns | 339.9 ns | 48.8% |
| 1 KiB | 320 | 3,100.1 ns | 1,306.3 ns | 57.9% | 2,434.2 ns | 1,136.4 ns | 53.3% |

The following tables compare the optimized managed implementation with the native Rust wrapper.

### AMD Ryzen 9 9950X (x64)

| Method  | N    | Mean       | Error     | StdDev  | Ratio | RatioSD | Gen0   | Code Size | Allocated | Alloc Ratio |
|-------- |----- |-----------:|----------:|--------:|------:|--------:|-------:|----------:|----------:|------------:|
| Managed | 64   |   145.1 ns |  16.40 ns | 0.90 ns |  1.00 |    0.00 | 0.0048 |  10,060 B |      80 B |        1.00 |
| Native  | 64   |   181.4 ns |  16.05 ns | 0.88 ns |  1.25 |    0.01 |      - |     933 B |         - |        0.00 |
|         |      |            |           |         |       |         |        |           |           |             |
| Managed | 256  |   383.6 ns | 181.46 ns | 9.95 ns |  1.00 |    0.00 | 0.0048 |  12,911 B |      80 B |        1.00 |
| Native  | 256  |   693.2 ns | 106.21 ns | 5.82 ns |  1.81 |    0.04 |      - |     933 B |         - |        0.00 |
|         |      |            |           |         |       |         |        |           |           |             |
| Managed | 1024 | 1,306.3 ns |  86.57 ns | 4.75 ns |  1.00 |    0.00 | 0.0038 |  13,043 B |      80 B |        1.00 |
| Native  | 1024 | 2,779.7 ns | 161.25 ns | 8.84 ns |  2.13 |    0.01 |      - |     933 B |         - |        0.00 |

### Apple M4 Pro (ARM64)

| Method  | N    | Mean       | Error    | StdDev  | Ratio | Gen0   | Allocated | Alloc Ratio |
|-------- |----- |-----------:|---------:|--------:|------:|-------:|----------:|------------:|
| Managed | 64   |   136.7 ns |  2.67 ns | 0.15 ns |  1.00 | 0.0095 |      80 B |        1.00 |
| Native  | 64   |   171.2 ns | 10.99 ns | 0.60 ns |  1.25 |      - |         - |        0.00 |
|         |      |            |          |         |       |        |           |             |
| Managed | 256  |   339.9 ns | 52.01 ns | 2.85 ns |  1.00 | 0.0095 |      80 B |        1.00 |
| Native  | 256  |   608.1 ns | 38.92 ns | 2.13 ns |  1.79 |      - |         - |        0.00 |
|         |      |            |          |         |       |        |           |             |
| Managed | 1024 | 1,136.4 ns | 32.97 ns | 1.81 ns |  1.00 | 0.0095 |      80 B |        1.00 |
| Native  | 1024 | 2,376.6 ns | 33.15 ns | 1.82 ns |  2.09 |      - |         - |        0.00 |

## Serial: `Blake3` vs `Blake3.Native` (`Hasher.Hash`)

At 512 KiB on x64, the full run favored native (38.56 µs vs 40.55 µs). A separate rerun
measured 38.63 µs for native and 38.67 µs for managed. The tables use the full run throughout.

### AMD Ryzen 9 9950X (x64)

| Method           | N        | Mean          | Error         | StdDev       | Ratio | RatioSD | Code Size | Allocated | Alloc Ratio |
|----------------- |--------- |--------------:|--------------:|-------------:|------:|--------:|----------:|----------:|------------:|
| 'Blake3 default' | 4        |      68.70 ns |      5.694 ns |     0.312 ns |  1.00 |    0.00 |   2,261 B |         - |          NA |
| 'Blake3 native'  | 4        |      76.84 ns |      3.414 ns |     0.187 ns |  1.12 |    0.00 |     352 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 100      |     109.73 ns |     24.127 ns |     1.322 ns |  1.00 |    0.00 |   2,239 B |         - |          NA |
| 'Blake3 native'  | 100      |     140.02 ns |     43.785 ns |     2.400 ns |  1.28 |    0.02 |     352 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 1000     |     966.54 ns |      9.144 ns |     0.501 ns |  1.00 |    0.00 |   2,246 B |         - |          NA |
| 'Blake3 native'  | 1000     |   1,017.11 ns |     43.780 ns |     2.400 ns |  1.05 |    0.00 |     352 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 10000    |   2,332.94 ns |     64.980 ns |     3.562 ns |  1.00 |    0.00 |  24,392 B |         - |          NA |
| 'Blake3 native'  | 10000    |   3,119.28 ns |    615.785 ns |    33.753 ns |  1.34 |    0.01 |     357 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 65536    |   4,998.04 ns |    356.094 ns |    19.519 ns |  1.00 |    0.00 |  28,208 B |         - |          NA |
| 'Blake3 native'  | 65536    |   5,124.07 ns |  2,157.385 ns |   118.254 ns |  1.03 |    0.02 |     357 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 100000   |   9,039.20 ns |    257.205 ns |    14.098 ns |  1.00 |    0.00 |  30,622 B |         - |          NA |
| 'Blake3 native'  | 100000   |   9,448.43 ns |    687.762 ns |    37.699 ns |  1.05 |    0.00 |     357 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 131072   |   9,763.03 ns |    577.456 ns |    31.652 ns |  1.00 |    0.00 |  28,208 B |         - |          NA |
| 'Blake3 native'  | 131072   |   9,809.51 ns |    539.256 ns |    29.558 ns |  1.00 |    0.00 |     357 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 262144   |  19,668.92 ns |  3,857.767 ns |   211.457 ns |  1.00 |    0.00 |  28,208 B |         - |          NA |
| 'Blake3 native'  | 262144   |  19,791.24 ns |  1,174.319 ns |    64.368 ns |  1.01 |    0.01 |     357 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 524288   |  40,545.65 ns |    257.025 ns |    14.088 ns |  1.00 |    0.00 |  28,208 B |         - |          NA |
| 'Blake3 native'  | 524288   |  38,555.59 ns |    754.835 ns |    41.375 ns |  0.95 |    0.00 |     357 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 1000000  |  75,263.94 ns |  5,035.997 ns |   276.040 ns |  1.00 |    0.00 |  30,542 B |         - |          NA |
| 'Blake3 native'  | 1000000  |  76,131.04 ns |  2,629.260 ns |   144.119 ns |  1.01 |    0.00 |     357 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 10000000 | 747,931.71 ns | 46,109.583 ns | 2,527.422 ns |  1.00 |    0.00 |  36,873 B |         - |          NA |
| 'Blake3 native'  | 10000000 | 761,660.58 ns | 40,719.721 ns | 2,231.985 ns |  1.02 |    0.00 |     357 B |         - |          NA |

### Apple M4 Pro (ARM64)

| Method           | N        | Mean            | Error          | StdDev       | Ratio | Allocated | Alloc Ratio |
|----------------- |--------- |----------------:|---------------:|-------------:|------:|----------:|------------:|
| 'Blake3 default' | 4        |        46.66 ns |       0.052 ns |     0.003 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 4        |        57.23 ns |       1.143 ns |     0.063 ns |  1.23 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 100      |        90.11 ns |       1.794 ns |     0.098 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 100      |        99.53 ns |       1.705 ns |     0.093 ns |  1.10 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 1000     |       725.02 ns |      70.633 ns |     3.872 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 1000     |       741.97 ns |      26.814 ns |     1.470 ns |  1.02 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 10000    |     3,938.28 ns |     170.588 ns |     9.351 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 10000    |     4,496.41 ns |       9.949 ns |     0.545 ns |  1.14 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 65536    |    18,380.98 ns |     487.253 ns |    26.708 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 65536    |    25,257.06 ns |   2,866.212 ns |   157.107 ns |  1.37 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 100000   |    28,265.19 ns |     955.491 ns |    52.374 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 100000   |    38,931.18 ns |   1,049.853 ns |    57.546 ns |  1.38 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 131072   |    35,860.87 ns |     732.642 ns |    40.159 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 131072   |    50,147.36 ns |   3,778.446 ns |   207.109 ns |  1.40 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 262144   |    70,105.20 ns |   3,914.940 ns |   214.591 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 262144   |   100,087.70 ns |   8,141.887 ns |   446.284 ns |  1.43 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 524288   |   139,980.42 ns |   4,464.418 ns |   244.710 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 524288   |   200,358.35 ns |  12,079.786 ns |   662.134 ns |  1.43 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 1000000  |   266,765.16 ns |  12,492.631 ns |   684.763 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 1000000  |   381,711.95 ns |  29,581.201 ns | 1,621.445 ns |  1.43 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 10000000 | 2,663,788.79 ns | 151,810.247 ns | 8,321.232 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 10000000 | 3,804,564.56 ns |   6,814.314 ns |   373.516 ns |  1.43 |         - |          NA |

## One-shot: other hash implementations

This comparison includes [`Blake3.Managed`](https://www.nuget.org/packages/Blake3.Managed/) 1.2.1
(shown as `Blake3 managed (ext)`), [Blake2Fast](https://github.com/saucecontrol/Blake2Fast)
(BLAKE2b) and `System.Security.Cryptography.SHA256`.

`Blake3.Managed` is an independently maintained package, not a previous or alternate package name
for this repository's managed implementation. Its one-shot `Hasher.Hash` API may use internal
parallelism for large inputs, so those large-input results are not a serial-to-serial comparison.

### AMD Ryzen 9 9950X (x64)

| Method                 | N        | Mean            | Error          | StdDev        | Ratio | RatioSD | Gen0   | Code Size | Allocated | Alloc Ratio |
|----------------------- |--------- |----------------:|---------------:|--------------:|------:|--------:|-------:|----------:|----------:|------------:|
| 'Blake3 default'       | 4        |        69.24 ns |       9.005 ns |      0.494 ns |  1.00 |    0.00 |      - |   2,261 B |         - |          NA |
| 'Blake3 managed (ext)' | 4        |        88.19 ns |       2.995 ns |      0.164 ns |  1.27 |    0.01 |      - |   3,741 B |         - |          NA |
| Blake2Fast             | 4        |       138.20 ns |       5.239 ns |      0.287 ns |  2.00 |    0.01 | 0.0052 |   5,638 B |      88 B |          NA |
| SHA256                 | 4        |       106.37 ns |       7.783 ns |      0.427 ns |  1.54 |    0.01 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 100      |       108.52 ns |       4.481 ns |      0.246 ns |  1.00 |    0.00 |      - |   2,239 B |         - |          NA |
| 'Blake3 managed (ext)' | 100      |       153.53 ns |      16.155 ns |      0.886 ns |  1.41 |    0.01 |      - |   3,990 B |         - |          NA |
| Blake2Fast             | 100      |       136.70 ns |      19.440 ns |      1.066 ns |  1.26 |    0.01 | 0.0052 |   5,632 B |      88 B |          NA |
| SHA256                 | 100      |       128.83 ns |       9.461 ns |      0.519 ns |  1.19 |    0.00 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 1000     |       945.13 ns |      44.777 ns |      2.454 ns |  1.00 |    0.00 |      - |   2,246 B |         - |          NA |
| 'Blake3 managed (ext)' | 1000     |     1,058.63 ns |     113.973 ns |      6.247 ns |  1.12 |    0.01 |      - |   3,990 B |         - |          NA |
| Blake2Fast             | 1000     |       957.43 ns |     110.872 ns |      6.077 ns |  1.01 |    0.01 | 0.0048 |   5,732 B |      88 B |          NA |
| SHA256                 | 1000     |       447.47 ns |      45.619 ns |      2.501 ns |  0.47 |    0.00 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 10000    |     2,332.41 ns |      53.829 ns |      2.951 ns |  1.00 |    0.00 |      - |  24,392 B |         - |          NA |
| 'Blake3 managed (ext)' | 10000    |     3,699.98 ns |     134.438 ns |      7.369 ns |  1.59 |    0.00 |      - |  18,500 B |      56 B |          NA |
| Blake2Fast             | 10000    |     9,294.00 ns |      71.027 ns |      3.893 ns |  3.98 |    0.00 |      - |   5,736 B |      88 B |          NA |
| SHA256                 | 10000    |     3,677.20 ns |     245.551 ns |     13.459 ns |  1.58 |    0.01 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 65536    |     4,971.93 ns |      16.370 ns |      0.897 ns |  1.00 |    0.00 |      - |  28,208 B |         - |          NA |
| 'Blake3 managed (ext)' | 65536    |    14,505.35 ns |     288.777 ns |     15.829 ns |  2.92 |    0.00 |      - |  18,466 B |      56 B |          NA |
| Blake2Fast             | 65536    |    60,198.54 ns |   4,788.848 ns |    262.493 ns | 12.11 |    0.05 |      - |   6,002 B |      88 B |          NA |
| SHA256                 | 65536    |    23,589.80 ns |     874.071 ns |     47.911 ns |  4.74 |    0.01 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 100000   |     8,994.93 ns |     230.312 ns |     12.624 ns |  1.00 |    0.00 |      - |  30,622 B |         - |          NA |
| 'Blake3 managed (ext)' | 100000   |    18,047.04 ns |     941.816 ns |     51.624 ns |  2.01 |    0.01 | 0.1221 |  32,057 B |    2403 B |          NA |
| Blake2Fast             | 100000   |    91,557.49 ns |   4,904.952 ns |    268.857 ns | 10.18 |    0.03 |      - |   5,464 B |      88 B |          NA |
| SHA256                 | 100000   |    35,875.17 ns |     837.308 ns |     45.896 ns |  3.99 |    0.01 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 131072   |     9,784.74 ns |     777.737 ns |     42.630 ns |  1.00 |    0.00 |      - |  28,208 B |         - |          NA |
| 'Blake3 managed (ext)' | 131072   |    19,504.58 ns |     683.084 ns |     37.442 ns |  1.99 |    0.01 | 0.1526 |  31,788 B |    2750 B |          NA |
| Blake2Fast             | 131072   |   120,115.13 ns |  17,413.505 ns |    954.493 ns | 12.28 |    0.10 |      - |   6,002 B |      88 B |          NA |
| SHA256                 | 131072   |    46,954.44 ns |     186.079 ns |     10.200 ns |  4.80 |    0.02 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 262144   |    19,297.16 ns |     835.921 ns |     45.820 ns |  1.00 |    0.00 |      - |  28,208 B |         - |          NA |
| 'Blake3 managed (ext)' | 262144   |    21,847.95 ns |     729.951 ns |     40.011 ns |  1.13 |    0.00 | 0.1831 |  31,842 B |    3204 B |          NA |
| Blake2Fast             | 262144   |   240,129.17 ns |   2,046.989 ns |    112.202 ns | 12.44 |    0.03 |      - |   6,005 B |      88 B |          NA |
| SHA256                 | 262144   |    94,485.64 ns |   1,818.584 ns |     99.683 ns |  4.90 |    0.01 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 524288   |    38,359.76 ns |     816.230 ns |     44.740 ns |  1.00 |    0.00 |      - |  28,208 B |         - |          NA |
| 'Blake3 managed (ext)' | 524288   |    25,409.43 ns |  11,968.842 ns |    656.053 ns |  0.66 |    0.01 | 0.2441 |  31,136 B |    4060 B |          NA |
| Blake2Fast             | 524288   |   479,384.88 ns |   2,051.233 ns |    112.435 ns | 12.50 |    0.01 |      - |   5,998 B |      88 B |          NA |
| SHA256                 | 524288   |   188,515.22 ns |  28,292.543 ns |  1,550.810 ns |  4.91 |    0.04 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 1000000  |    74,440.41 ns |   4,037.205 ns |    221.293 ns |  1.00 |    0.00 |      - |  30,542 B |         - |          NA |
| 'Blake3 managed (ext)' | 1000000  |    29,099.61 ns |   2,346.813 ns |    128.637 ns |  0.39 |    0.00 | 0.3052 |  31,234 B |    5068 B |          NA |
| Blake2Fast             | 1000000  |   916,862.73 ns |   6,282.672 ns |    344.374 ns | 12.32 |    0.03 |      - |   5,726 B |      88 B |          NA |
| SHA256                 | 1000000  |   359,774.19 ns |  31,339.468 ns |  1,717.822 ns |  4.83 |    0.02 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 10000000 |   750,378.06 ns |  49,143.029 ns |  2,693.695 ns |  1.00 |    0.00 |      - |  36,878 B |         - |          NA |
| 'Blake3 managed (ext)' | 10000000 |   177,977.43 ns |  75,776.561 ns |  4,153.569 ns |  0.24 |    0.00 | 0.2441 |  39,239 B |    7340 B |          NA |
| Blake2Fast             | 10000000 | 9,330,076.56 ns | 534,932.082 ns | 29,321.433 ns | 12.43 |    0.05 |      - |   5,998 B |      88 B |          NA |
| SHA256                 | 10000000 | 3,578,252.73 ns |  31,423.009 ns |  1,722.401 ns |  4.77 |    0.01 |      - |     342 B |         - |          NA |

### Apple M4 Pro (ARM64)

| Method                 | N        | Mean            | Error          | StdDev        | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|----------------------- |--------- |----------------:|---------------:|--------------:|------:|--------:|-------:|----------:|------------:|
| 'Blake3 default'       | 4        |        43.98 ns |       1.111 ns |      0.061 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 4        |        64.90 ns |       1.318 ns |      0.072 ns |  1.48 |    0.00 |      - |         - |          NA |
| Blake2Fast             | 4        |        88.96 ns |       1.281 ns |      0.070 ns |  2.02 |    0.00 | 0.0105 |      88 B |          NA |
| SHA256                 | 4        |       538.09 ns |      44.366 ns |      2.432 ns | 12.23 |    0.05 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 100      |        85.91 ns |       4.041 ns |      0.221 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 100      |       121.24 ns |       0.639 ns |      0.035 ns |  1.41 |    0.00 |      - |         - |          NA |
| Blake2Fast             | 100      |        89.37 ns |       2.170 ns |      0.119 ns |  1.04 |    0.00 | 0.0105 |      88 B |          NA |
| SHA256                 | 100      |       519.76 ns |      21.075 ns |      1.155 ns |  6.05 |    0.02 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 1000     |       702.22 ns |      11.993 ns |      0.657 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 1000     |       928.07 ns |      27.741 ns |      1.521 ns |  1.32 |    0.00 |      - |         - |          NA |
| Blake2Fast             | 1000     |       625.15 ns |      80.008 ns |      4.385 ns |  0.89 |    0.01 | 0.0105 |      88 B |          NA |
| SHA256                 | 1000     |       742.42 ns |      62.534 ns |      3.428 ns |  1.06 |    0.00 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 10000    |     3,868.54 ns |      88.879 ns |      4.872 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 10000    |     5,783.61 ns |      83.422 ns |      4.573 ns |  1.50 |    0.00 |      - |         - |          NA |
| Blake2Fast             | 10000    |     6,153.18 ns |     666.395 ns |     36.527 ns |  1.59 |    0.01 | 0.0076 |      88 B |          NA |
| SHA256                 | 10000    |     3,376.06 ns |      86.760 ns |      4.756 ns |  0.87 |    0.00 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 65536    |    18,241.75 ns |     272.665 ns |     14.946 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 65536    |    32,824.63 ns |   1,143.462 ns |     62.677 ns |  1.80 |    0.00 |      - |         - |          NA |
| Blake2Fast             | 65536    |    39,489.74 ns |     164.874 ns |      9.037 ns |  2.16 |    0.00 |      - |      88 B |          NA |
| SHA256                 | 65536    |    19,389.56 ns |      70.641 ns |      3.872 ns |  1.06 |    0.00 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 100000   |    28,128.89 ns |     414.690 ns |     22.731 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 100000   |    49,437.77 ns |   2,956.206 ns |    162.040 ns |  1.76 |    0.01 |      - |         - |          NA |
| Blake2Fast             | 100000   |    60,608.83 ns |   6,270.526 ns |    343.709 ns |  2.15 |    0.01 |      - |      88 B |          NA |
| SHA256                 | 100000   |    29,257.13 ns |     102.467 ns |      5.617 ns |  1.04 |    0.00 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 131072   |    35,716.65 ns |     818.535 ns |     44.867 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 131072   |    64,719.57 ns |   2,640.328 ns |    144.725 ns |  1.81 |    0.00 |      - |         - |          NA |
| Blake2Fast             | 131072   |    79,289.40 ns |     457.326 ns |     25.068 ns |  2.22 |    0.00 |      - |      88 B |          NA |
| SHA256                 | 131072   |    38,318.24 ns |     307.907 ns |     16.877 ns |  1.07 |    0.00 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 262144   |    70,438.67 ns |   2,421.896 ns |    132.752 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 262144   |   128,774.43 ns |     652.806 ns |     35.782 ns |  1.83 |    0.00 |      - |         - |          NA |
| Blake2Fast             | 262144   |   158,837.22 ns |   2,605.839 ns |    142.835 ns |  2.25 |    0.00 |      - |      88 B |          NA |
| SHA256                 | 262144   |    76,088.72 ns |     902.462 ns |     49.467 ns |  1.08 |    0.00 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 524288   |   140,454.44 ns |   6,167.211 ns |    338.046 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 524288   |   257,294.67 ns |  10,181.353 ns |    558.074 ns |  1.83 |    0.01 |      - |         - |          NA |
| Blake2Fast             | 524288   |   317,957.44 ns |   6,618.414 ns |    362.778 ns |  2.26 |    0.01 |      - |      88 B |          NA |
| SHA256                 | 524288   |   151,618.81 ns |   3,678.609 ns |    201.637 ns |  1.08 |    0.00 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 1000000  |   268,547.31 ns |   6,996.650 ns |    383.510 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 1000000  |   490,703.10 ns |  17,505.940 ns |    959.560 ns |  1.83 |    0.00 |      - |         - |          NA |
| Blake2Fast             | 1000000  |   605,965.40 ns |   9,937.302 ns |    544.697 ns |  2.26 |    0.00 |      - |      88 B |          NA |
| SHA256                 | 1000000  |   288,391.09 ns |   1,462.371 ns |     80.158 ns |  1.07 |    0.00 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 10000000 | 2,682,077.80 ns | 104,759.635 ns |  5,742.229 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 10000000 | 4,901,919.27 ns | 314,837.629 ns | 17,257.313 ns |  1.83 |    0.01 |      - |         - |          NA |
| Blake2Fast             | 10000000 | 6,077,183.16 ns | 168,013.601 ns |  9,209.392 ns |  2.27 |    0.01 |      - |      88 B |          NA |
| SHA256                 | 10000000 | 2,878,799.53 ns |   8,198.501 ns |    449.388 ns |  1.07 |    0.00 |      - |         - |          NA |

## Explicit parallel hashing (`Hasher.UpdateWithJoin`)

Both implementations create, update, finalize and dispose one hasher per operation.
The input size at which parallel hashing pays off depends on the CPU and available cores.

### AMD Ryzen 9 9950X (x64)

| Method                   | N        | Mean      | Error      | StdDev    | Ratio | RatioSD | Gen0   | Code Size | Allocated | Alloc Ratio |
|------------------------- |--------- |----------:|-----------:|----------:|------:|--------:|-------:|----------:|----------:|------------:|
| 'Blake3 parallel'        | 524288   |  15.70 μs |   3.538 μs |  0.194 μs |  1.00 |    0.00 | 0.1526 |  73,187 B |    2879 B |        1.00 |
| 'Blake3 native parallel' | 524288   |  19.04 μs |  17.508 μs |  0.960 μs |  1.21 |    0.05 |      - |     427 B |         - |        0.00 |
|                          |          |           |            |           |       |         |        |           |           |             |
| 'Blake3 parallel'        | 1000000  |  19.09 μs |   8.739 μs |  0.479 μs |  1.00 |    0.00 | 0.2747 |  58,887 B |    4591 B |        1.00 |
| 'Blake3 native parallel' | 1000000  | 253.02 μs | 496.984 μs | 27.241 μs | 13.26 |    1.27 |      - |     427 B |         - |        0.00 |
|                          |          |           |            |           |       |         |        |           |           |             |
| 'Blake3 parallel'        | 10000000 |  77.12 μs |  22.909 μs |  1.256 μs |  1.00 |    0.00 | 0.3662 |  61,702 B |    7918 B |        1.00 |
| 'Blake3 native parallel' | 10000000 | 131.05 μs | 127.713 μs |  7.000 μs |  1.70 |    0.08 |      - |     427 B |         - |        0.00 |

### Apple M4 Pro (ARM64)

| Method                   | N        | Mean      | Error     | StdDev   | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------- |--------- |----------:|----------:|---------:|------:|--------:|-------:|----------:|------------:|
| 'Blake3 parallel'        | 524288   |  37.85 μs |  0.262 μs | 0.014 μs |  1.00 |    0.00 | 0.3662 |    3068 B |        1.00 |
| 'Blake3 native parallel' | 524288   |  78.43 μs |  2.631 μs | 0.144 μs |  2.07 |    0.00 |      - |         - |        0.00 |
|                          |          |           |           |          |       |         |        |           |             |
| 'Blake3 parallel'        | 1000000  |  60.00 μs |  7.017 μs | 0.385 μs |  1.00 |    0.00 | 0.4883 |    4488 B |        1.00 |
| 'Blake3 native parallel' | 1000000  | 259.33 μs | 39.917 μs | 2.188 μs |  4.32 |    0.04 |      - |         - |        0.00 |
|                          |          |           |           |          |       |         |        |           |             |
| 'Blake3 parallel'        | 10000000 | 318.33 μs | 10.622 μs | 0.582 μs |  1.00 |    0.00 | 0.4883 |    4622 B |        1.00 |
| 'Blake3 native parallel' | 10000000 | 635.94 μs | 21.834 μs | 1.197 μs |  2.00 |    0.00 |      - |         - |        0.00 |
