# Benchmarks

[Back to the main README](../readme.md)

> **Highlights**
>
> - Hashing 64 B in 20 updates took **88 ns on x64** and **81 ns on ARM64** with managed
>   `Blake3`, compared with 181 ns and 167 ns for `Blake3.Native`. Managed allocation per
>   incremental hasher fell from 80 B to 64 B compared with 3.0.5.
> - How the input is split matters. For 1 KiB in 320 updates, managed hashing took less than
>   half the native time on both machines. For the same input in one update, native was faster.
> - At 10 MB, managed `Hasher.UpdateWithJoin` reached **120 GB/s on x64** and **30.7 GB/s on
>   ARM64**, about 9.0× and 8.2× the respective serial throughput.

## Method and environments

The original comparisons use the code merged in [#41](https://github.com/xoofx/Blake3.NET/pull/41)
(`6288d8d`). The [3.1 API benchmarks](#31-api-benchmarks) are a separate run. Both use
[BenchmarkDotNet](https://github.com/dotnet/BenchmarkDotNet/) 0.16.0-preview.2 in Release mode
with one launch, three warmup iterations and three measurement iterations (`ShortRun`).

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
Each operation creates a keyed or unkeyed hasher, writes the input, finalizes a 32-byte
digest and disposes the hasher.

The table compares managed 3.0.5 (`0efb191`) with #41 (`9d7608c`) using the same benchmark
sources on both revisions. Reductions are in mean time for the whole operation, not per call.

| Mode | Input | Calls | x64 before | x64 after | Reduction | ARM64 before | ARM64 after | Reduction |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Unkeyed | 64 B | 20 | 199.2 ns | 88.23 ns | 55.7% | 133.9 ns | 81.33 ns | 39.3% |
| Unkeyed | 256 B | 80 | 438.8 ns | 321.02 ns | 26.8% | 336.2 ns | 283.13 ns | 15.8% |
| Unkeyed | 1 KiB | 320 | 1,627.3 ns | 1,243.46 ns | 23.6% | 1,133.7 ns | 1,080.73 ns | 4.7% |
| Keyed | 64 B | 20 | 164.3 ns | 85.04 ns | 48.2% | 138.2 ns | 82.36 ns | 40.4% |
| Keyed | 256 B | 80 | 469.1 ns | 319.20 ns | 32.0% | 336.9 ns | 285.83 ns | 15.2% |
| Keyed | 1 KiB | 320 | 1,364.3 ns | 1,250.95 ns | 8.3% | 1,102.1 ns | 1,080.82 ns | 1.9% |

The full x64 runs also differed by up to 27% for the unchanged native control. In a separate
reverse-order run, managed time at 64 B fell by 39% unkeyed and 33% keyed, but the unkeyed
1 KiB case took 8% longer. The tables report the full runs, not the reruns.

### AMD Ryzen 9 9950X (x64)

| Method  | Keyed | N    | Mean        | Error      | StdDev    | Ratio | RatioSD | Gen0   | Code Size | Allocated | Alloc Ratio |
|-------- |------ |----- |------------:|-----------:|----------:|------:|--------:|-------:|----------:|----------:|------------:|
| Managed | False | 64   |    88.23 ns |  61.412 ns |  3.366 ns |  1.00 |    0.00 | 0.0038 |   3,837 B |      64 B |        1.00 |
| Native  | False | 64   |   181.48 ns |  22.285 ns |  1.222 ns |  2.06 |    0.07 |      - |   1,016 B |         - |        0.00 |
|         |       |      |             |            |           |       |         |        |           |           |             |
| Managed | False | 256  |   321.02 ns |  64.761 ns |  3.550 ns |  1.00 |    0.00 | 0.0038 |  11,398 B |      64 B |        1.00 |
| Native  | False | 256  |   698.96 ns |  29.322 ns |  1.607 ns |  2.18 |    0.02 |      - |   1,016 B |         - |        0.00 |
|         |       |      |             |            |           |       |         |        |           |           |             |
| Managed | False | 1024 | 1,243.46 ns |  13.068 ns |  0.716 ns |  1.00 |    0.00 | 0.0038 |   7,060 B |      64 B |        1.00 |
| Native  | False | 1024 | 2,743.30 ns | 199.960 ns | 10.960 ns |  2.21 |    0.01 |      - |   1,016 B |         - |        0.00 |
|         |       |      |             |            |           |       |         |        |           |           |             |
| Managed | True  | 64   |    85.04 ns |   2.233 ns |  0.122 ns |  1.00 |    0.00 | 0.0038 |   8,946 B |      64 B |        1.00 |
| Native  | True  | 64   |   181.00 ns |  16.621 ns |  0.911 ns |  2.13 |    0.01 |      - |   1,013 B |         - |        0.00 |
|         |       |      |             |            |           |       |         |        |           |           |             |
| Managed | True  | 256  |   319.20 ns |   3.126 ns |  0.171 ns |  1.00 |    0.00 | 0.0038 |  11,897 B |      64 B |        1.00 |
| Native  | True  | 256  |   696.70 ns |  25.807 ns |  1.415 ns |  2.18 |    0.00 |      - |   1,013 B |         - |        0.00 |
|         |       |      |             |            |           |       |         |        |           |           |             |
| Managed | True  | 1024 | 1,250.95 ns |  58.272 ns |  3.194 ns |  1.00 |    0.00 | 0.0038 |  11,912 B |      64 B |        1.00 |
| Native  | True  | 1024 | 2,747.22 ns | 173.490 ns |  9.510 ns |  2.20 |    0.01 |      - |   1,013 B |         - |        0.00 |

### Apple M4 Pro (ARM64)

| Method  | Keyed | N    | Mean        | Error      | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|-------- |------ |----- |------------:|-----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Managed | False | 64   |    81.33 ns |   1.558 ns |  0.085 ns |  1.00 |    0.00 | 0.0076 |      64 B |        1.00 |
| Native  | False | 64   |   167.12 ns |   8.771 ns |  0.481 ns |  2.05 |    0.01 |      - |         - |        0.00 |
|         |       |      |             |            |           |       |         |        |           |             |
| Managed | False | 256  |   283.13 ns |  16.852 ns |  0.924 ns |  1.00 |    0.00 | 0.0076 |      64 B |        1.00 |
| Native  | False | 256  |   613.14 ns |  61.710 ns |  3.383 ns |  2.17 |    0.01 |      - |         - |        0.00 |
|         |       |      |             |            |           |       |         |        |           |             |
| Managed | False | 1024 | 1,080.73 ns |  29.754 ns |  1.631 ns |  1.00 |    0.00 | 0.0076 |      64 B |        1.00 |
| Native  | False | 1024 | 2,387.97 ns | 336.024 ns | 18.419 ns |  2.21 |    0.02 |      - |         - |        0.00 |
|         |       |      |             |            |           |       |         |        |           |             |
| Managed | True  | 64   |    82.36 ns |   0.410 ns |  0.022 ns |  1.00 |    0.00 | 0.0076 |      64 B |        1.00 |
| Native  | True  | 64   |   166.66 ns |   4.632 ns |  0.254 ns |  2.02 |    0.00 |      - |         - |        0.00 |
|         |       |      |             |            |           |       |         |        |           |             |
| Managed | True  | 256  |   285.83 ns |   8.366 ns |  0.459 ns |  1.00 |    0.00 | 0.0076 |      64 B |        1.00 |
| Native  | True  | 256  |   611.14 ns | 139.708 ns |  7.658 ns |  2.14 |    0.02 |      - |         - |        0.00 |
|         |       |      |             |            |           |       |         |        |           |             |
| Managed | True  | 1024 | 1,080.82 ns |  60.425 ns |  3.312 ns |  1.00 |    0.00 | 0.0076 |      64 B |        1.00 |
| Native  | True  | 1024 | 2,365.84 ns | 183.622 ns | 10.065 ns |  2.19 |    0.01 |      - |         - |        0.00 |

## Single-update lifecycle (`Hasher.Update`)

`SmallUpdateLifecycleBenchmarks` compares fresh unkeyed hashers. The empty case skips the
update to measure creation, finalization and disposal alone. Every other case calls `Update`
once. At 1,024 B the input fits in one BLAKE3 chunk; at 1,025 B the managed hasher also
rents a chaining-value stack. Pool rentals are not necessarily new managed allocations.

### AMD Ryzen 9 9950X (x64)

| Method  | N     | Mean         | Error        | StdDev     | Ratio | Gen0   | Code Size | Allocated | Alloc Ratio |
|-------- |------ |-------------:|-------------:|-----------:|------:|-------:|----------:|----------:|------------:|
| Managed | 0     |     67.60 ns |     7.052 ns |   0.387 ns |  1.00 | 0.0038 |   3,886 B |      64 B |        1.00 |
| Native  | 0     |     82.18 ns |     2.979 ns |   0.163 ns |  1.22 |      - |     281 B |         - |        0.00 |
|         |       |              |              |            |       |        |           |           |             |
| Managed | 64    |     78.33 ns |    18.112 ns |   0.993 ns |  1.00 | 0.0038 |   7,984 B |      64 B |        1.00 |
| Native  | 64    |     89.93 ns |     7.184 ns |   0.394 ns |  1.15 |      - |     496 B |         - |        0.00 |
|         |       |              |              |            |       |        |           |           |             |
| Managed | 1024  |  1,161.45 ns |    20.880 ns |   1.145 ns |  1.00 | 0.0038 |  10,923 B |      64 B |        1.00 |
| Native  | 1024  |  1,014.93 ns |   252.942 ns |  13.865 ns |  0.87 |      - |     496 B |         - |        0.00 |
|         |       |              |              |            |       |        |           |           |             |
| Managed | 1025  |  1,127.32 ns |    35.629 ns |   1.953 ns |  1.00 | 0.0038 |  15,424 B |      64 B |        1.00 |
| Native  | 1025  |  1,141.45 ns |    31.857 ns |   1.746 ns |  1.01 |      - |     501 B |         - |        0.00 |
|         |       |              |              |            |       |        |           |           |             |
| Managed | 65536 | 10,184.71 ns | 2,421.855 ns | 132.750 ns |  1.00 |      - |  62,530 B |      64 B |        1.00 |
| Native  | 65536 |  5,001.76 ns |    92.161 ns |   5.052 ns |  0.49 |      - |     501 B |         - |        0.00 |

### Apple M4 Pro (ARM64)

| Method  | N     | Mean         | Error        | StdDev    | Ratio | Gen0   | Allocated | Alloc Ratio |
|-------- |------ |-------------:|-------------:|----------:|------:|-------:|----------:|------------:|
| Managed | 0     |     62.52 ns |     3.053 ns |  0.167 ns |  1.00 | 0.0076 |      64 B |        1.00 |
| Native  | 0     |     65.43 ns |     0.491 ns |  0.027 ns |  1.05 |      - |         - |        0.00 |
|         |       |              |              |           |       |        |           |             |
| Managed | 64    |     64.35 ns |     0.888 ns |  0.049 ns |  1.00 | 0.0076 |      64 B |        1.00 |
| Native  | 64    |     73.46 ns |     1.345 ns |  0.074 ns |  1.14 |      - |         - |        0.00 |
|         |       |              |              |           |       |        |           |             |
| Managed | 1024  |    825.39 ns |    26.972 ns |  1.478 ns |  1.00 | 0.0076 |      64 B |        1.00 |
| Native  | 1024  |    746.63 ns |    20.855 ns |  1.143 ns |  0.90 |      - |         - |        0.00 |
|         |       |              |              |           |       |        |           |             |
| Managed | 1025  |    854.66 ns |    15.561 ns |  0.853 ns |  1.00 | 0.0076 |      64 B |        1.00 |
| Native  | 1025  |    854.20 ns |     5.622 ns |  0.308 ns |  1.00 |      - |         - |        0.00 |
|         |       |              |              |           |       |        |           |             |
| Managed | 65536 | 20,551.00 ns | 1,059.811 ns | 58.092 ns |  1.00 |      - |      64 B |        1.00 |
| Native  | 65536 | 25,402.39 ns |   737.481 ns | 40.424 ns |  1.24 |      - |         - |        0.00 |

## Serial: `Blake3` vs `Blake3.Native` (`Hasher.Hash`)

These calls hash the entire input without creating an incremental hasher. Neither implementation
allocated managed memory. The ARM64 100-byte result varied: the full run measured 100.30 ns
for managed hashing, while two focused reruns measured 85.97 ns and 87.82 ns.

### AMD Ryzen 9 9950X (x64)

| Method           | N        | Mean          | Error         | StdDev       | Ratio | RatioSD | Code Size | Allocated | Alloc Ratio |
|----------------- |--------- |--------------:|--------------:|-------------:|------:|--------:|----------:|----------:|------------:|
| 'Blake3 default' | 4        |      73.04 ns |     24.119 ns |     1.322 ns |  1.00 |    0.00 |   2,261 B |         - |          NA |
| 'Blake3 native'  | 4        |      80.45 ns |     24.471 ns |     1.341 ns |  1.10 |    0.02 |     352 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 100      |     111.94 ns |     14.969 ns |     0.820 ns |  1.00 |    0.00 |   2,239 B |         - |          NA |
| 'Blake3 native'  | 100      |     140.56 ns |      8.971 ns |     0.492 ns |  1.26 |    0.01 |     352 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 1000     |     992.69 ns |    130.870 ns |     7.173 ns |  1.00 |    0.00 |   2,246 B |         - |          NA |
| 'Blake3 native'  | 1000     |   1,025.28 ns |    184.474 ns |    10.112 ns |  1.03 |    0.01 |     352 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 10000    |   2,439.97 ns |    526.123 ns |    28.839 ns |  1.00 |    0.00 |  24,392 B |         - |          NA |
| 'Blake3 native'  | 10000    |   3,241.62 ns |    497.190 ns |    27.253 ns |  1.33 |    0.02 |     357 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 65536    |   5,210.39 ns |  1,178.808 ns |    64.614 ns |  1.00 |    0.00 |  28,208 B |         - |          NA |
| 'Blake3 native'  | 65536    |   5,153.60 ns |    775.694 ns |    42.518 ns |  0.99 |    0.01 |     357 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 100000   |   9,681.33 ns |  1,976.683 ns |   108.349 ns |  1.00 |    0.00 |  30,622 B |         - |          NA |
| 'Blake3 native'  | 100000   |   9,526.04 ns |  2,295.889 ns |   125.845 ns |  0.98 |    0.01 |     357 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 131072   |   9,758.30 ns |    210.307 ns |    11.528 ns |  1.00 |    0.00 |  28,208 B |         - |          NA |
| 'Blake3 native'  | 131072   |   9,990.42 ns |  2,543.039 ns |   139.393 ns |  1.02 |    0.01 |     357 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 262144   |  19,745.05 ns |  5,814.144 ns |   318.693 ns |  1.00 |    0.00 |  28,208 B |         - |          NA |
| 'Blake3 native'  | 262144   |  20,137.32 ns |  5,068.191 ns |   277.805 ns |  1.02 |    0.02 |     357 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 524288   |  40,081.43 ns |  8,281.936 ns |   453.961 ns |  1.00 |    0.00 |  28,208 B |         - |          NA |
| 'Blake3 native'  | 524288   |  39,816.30 ns | 11,109.269 ns |   608.936 ns |  0.99 |    0.02 |     357 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 1000000  |  77,781.65 ns | 17,326.017 ns |   949.697 ns |  1.00 |    0.00 |  30,542 B |         - |          NA |
| 'Blake3 native'  | 1000000  |  77,365.54 ns | 18,091.045 ns |   991.631 ns |  0.99 |    0.02 |     357 B |         - |          NA |
|                  |          |               |               |              |       |         |           |           |             |
| 'Blake3 default' | 10000000 | 748,235.81 ns | 56,928.180 ns | 3,120.426 ns |  1.00 |    0.00 |  36,873 B |         - |          NA |
| 'Blake3 native'  | 10000000 | 764,319.11 ns | 44,524.218 ns | 2,440.523 ns |  1.02 |    0.00 |     357 B |         - |          NA |

### Apple M4 Pro (ARM64)

| Method           | N        | Mean            | Error          | StdDev       | Ratio | Allocated | Alloc Ratio |
|----------------- |--------- |----------------:|---------------:|-------------:|------:|----------:|------------:|
| 'Blake3 default' | 4        |        47.18 ns |       0.505 ns |     0.028 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 4        |        56.58 ns |       1.333 ns |     0.073 ns |  1.20 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 100      |       100.30 ns |       1.084 ns |     0.059 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 100      |        98.22 ns |       2.579 ns |     0.141 ns |  0.98 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 1000     |       726.85 ns |      96.734 ns |     5.302 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 1000     |       731.25 ns |      31.885 ns |     1.748 ns |  1.01 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 10000    |     3,900.50 ns |     133.162 ns |     7.299 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 10000    |     4,492.35 ns |      10.724 ns |     0.588 ns |  1.15 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 65536    |    18,115.70 ns |     374.893 ns |    20.549 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 65536    |    24,972.42 ns |     180.994 ns |     9.921 ns |  1.38 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 100000   |    27,884.78 ns |   1,192.847 ns |    65.384 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 100000   |    38,717.82 ns |      98.599 ns |     5.405 ns |  1.39 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 131072   |    35,459.72 ns |     625.728 ns |    34.298 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 131072   |    49,885.59 ns |     319.982 ns |    17.539 ns |  1.41 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 262144   |    69,572.25 ns |   4,887.881 ns |   267.921 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 262144   |    99,914.70 ns |   4,497.595 ns |   246.528 ns |  1.44 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 524288   |   139,814.36 ns |   5,461.522 ns |   299.364 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 524288   |   200,084.08 ns |  12,115.184 ns |   664.074 ns |  1.43 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 1000000  |   266,830.13 ns |   6,749.514 ns |   369.964 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 1000000  |   381,942.15 ns |  31,534.691 ns | 1,728.523 ns |  1.43 |         - |          NA |
|                  |          |                 |                |              |       |           |             |
| 'Blake3 default' | 10000000 | 2,673,091.53 ns | 151,466.347 ns | 8,302.382 ns |  1.00 |         - |          NA |
| 'Blake3 native'  | 10000000 | 3,808,119.47 ns |  16,047.179 ns |   879.600 ns |  1.42 |         - |          NA |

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
| 'Blake3 default'       | 4        |        71.78 ns |      15.208 ns |      0.834 ns |  1.00 |    0.00 |      - |   2,261 B |         - |          NA |
| 'Blake3 managed (ext)' | 4        |        93.70 ns |      21.428 ns |      1.175 ns |  1.31 |    0.02 |      - |   3,741 B |         - |          NA |
| Blake2Fast             | 4        |       144.70 ns |      19.811 ns |      1.086 ns |  2.02 |    0.02 | 0.0052 |   5,638 B |      88 B |          NA |
| SHA256                 | 4        |       122.61 ns |     188.513 ns |     10.333 ns |  1.71 |    0.13 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 100      |       112.84 ns |       5.081 ns |      0.278 ns |  1.00 |    0.00 |      - |   2,239 B |         - |          NA |
| 'Blake3 managed (ext)' | 100      |       164.80 ns |     101.366 ns |      5.556 ns |  1.46 |    0.04 |      - |   3,990 B |         - |          NA |
| Blake2Fast             | 100      |       136.59 ns |       5.354 ns |      0.293 ns |  1.21 |    0.00 | 0.0052 |   5,632 B |      88 B |          NA |
| SHA256                 | 100      |       140.59 ns |      73.512 ns |      4.029 ns |  1.25 |    0.03 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 1000     |       990.33 ns |     114.824 ns |      6.294 ns |  1.00 |    0.00 |      - |   2,246 B |         - |          NA |
| 'Blake3 managed (ext)' | 1000     |     1,066.88 ns |      32.521 ns |      1.783 ns |  1.08 |    0.01 |      - |   3,990 B |         - |          NA |
| Blake2Fast             | 1000     |     1,000.45 ns |     137.846 ns |      7.556 ns |  1.01 |    0.01 | 0.0038 |   5,732 B |      88 B |          NA |
| SHA256                 | 1000     |       480.03 ns |     230.914 ns |     12.657 ns |  0.48 |    0.01 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 10000    |     2,429.39 ns |     874.590 ns |     47.939 ns |  1.00 |    0.00 |      - |  24,392 B |         - |          NA |
| 'Blake3 managed (ext)' | 10000    |     3,965.83 ns |   1,022.882 ns |     56.068 ns |  1.63 |    0.03 |      - |  18,559 B |      56 B |          NA |
| Blake2Fast             | 10000    |     9,857.74 ns |   2,246.501 ns |    123.138 ns |  4.06 |    0.08 |      - |   5,736 B |      88 B |          NA |
| SHA256                 | 10000    |     3,954.57 ns |   1,094.004 ns |     59.966 ns |  1.63 |    0.04 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 65536    |     5,231.33 ns |   1,050.392 ns |     57.576 ns |  1.00 |    0.00 |      - |  28,208 B |         - |          NA |
| 'Blake3 managed (ext)' | 65536    |    16,131.97 ns |   2,792.463 ns |    153.064 ns |  3.08 |    0.04 |      - |  18,525 B |      56 B |          NA |
| Blake2Fast             | 65536    |    61,167.27 ns |   8,904.616 ns |    488.092 ns | 11.69 |    0.14 |      - |   6,002 B |      88 B |          NA |
| SHA256                 | 65536    |    23,630.45 ns |   1,913.153 ns |    104.866 ns |  4.52 |    0.05 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 100000   |     9,022.46 ns |     322.889 ns |     17.699 ns |  1.00 |    0.00 |      - |  30,622 B |         - |          NA |
| 'Blake3 managed (ext)' | 100000   |    18,350.78 ns |   4,416.626 ns |    242.090 ns |  2.03 |    0.02 | 0.1221 |  27,372 B |    2390 B |          NA |
| Blake2Fast             | 100000   |    91,607.35 ns |   3,365.736 ns |    184.487 ns | 10.15 |    0.02 |      - |   5,736 B |      88 B |          NA |
| SHA256                 | 100000   |    35,972.27 ns |   2,743.639 ns |    150.388 ns |  3.99 |    0.02 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 131072   |     9,729.09 ns |     288.919 ns |     15.837 ns |  1.00 |    0.00 |      - |  28,208 B |         - |          NA |
| 'Blake3 managed (ext)' | 131072   |    20,607.00 ns |   1,070.098 ns |     58.656 ns |  2.12 |    0.01 | 0.1526 |  27,776 B |    2756 B |          NA |
| Blake2Fast             | 131072   |   120,357.24 ns |   8,225.809 ns |    450.884 ns | 12.37 |    0.04 |      - |   6,002 B |      88 B |          NA |
| SHA256                 | 131072   |    47,331.81 ns |   6,719.733 ns |    368.331 ns |  4.86 |    0.03 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 262144   |    19,285.93 ns |     754.768 ns |     41.371 ns |  1.00 |    0.00 |      - |  28,208 B |         - |          NA |
| 'Blake3 managed (ext)' | 262144   |    20,923.69 ns |   1,150.787 ns |     63.079 ns |  1.08 |    0.00 | 0.1831 |  31,750 B |    3205 B |          NA |
| Blake2Fast             | 262144   |   241,669.86 ns |  33,945.406 ns |  1,860.662 ns | 12.53 |    0.09 |      - |   5,998 B |      88 B |          NA |
| SHA256                 | 262144   |    94,961.20 ns |  13,299.964 ns |    729.016 ns |  4.92 |    0.03 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 524288   |    38,590.86 ns |   1,703.694 ns |     93.385 ns |  1.00 |    0.00 |      - |  28,208 B |         - |          NA |
| 'Blake3 managed (ext)' | 524288   |    25,048.07 ns |     898.333 ns |     49.241 ns |  0.65 |    0.00 | 0.2441 |  27,047 B |    4049 B |          NA |
| Blake2Fast             | 524288   |   482,406.41 ns |   7,379.145 ns |    404.476 ns | 12.50 |    0.03 |      - |   5,998 B |      88 B |          NA |
| SHA256                 | 524288   |   188,827.03 ns |  10,418.397 ns |    571.067 ns |  4.89 |    0.02 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 1000000  |    75,060.88 ns |   3,154.537 ns |    172.911 ns |  1.00 |    0.00 |      - |  30,542 B |         - |          NA |
| 'Blake3 managed (ext)' | 1000000  |    29,605.63 ns |   2,964.105 ns |    162.473 ns |  0.39 |    0.00 | 0.3052 |  27,519 B |    5077 B |          NA |
| Blake2Fast             | 1000000  |   923,057.58 ns | 138,062.855 ns |  7,567.691 ns | 12.30 |    0.09 |      - |   5,726 B |      88 B |          NA |
| SHA256                 | 1000000  |   359,701.22 ns |  12,214.431 ns |    669.514 ns |  4.79 |    0.01 |      - |     342 B |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |           |             |
| 'Blake3 default'       | 10000000 |   811,322.20 ns |  33,944.725 ns |  1,860.625 ns |  1.00 |    0.00 |      - |  36,878 B |         - |          NA |
| 'Blake3 managed (ext)' | 10000000 |   185,227.73 ns | 132,057.513 ns |  7,238.518 ns |  0.23 |    0.01 | 0.2441 |  35,126 B |    7200 B |          NA |
| Blake2Fast             | 10000000 | 9,178,033.85 ns | 763,938.098 ns | 41,874.025 ns | 11.31 |    0.05 |      - |   5,998 B |      88 B |          NA |
| SHA256                 | 10000000 | 3,597,844.40 ns |  56,742.140 ns |  3,110.228 ns |  4.43 |    0.01 |      - |     342 B |         - |          NA |

### Apple M4 Pro (ARM64)

| Method                 | N        | Mean            | Error          | StdDev        | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|----------------------- |--------- |----------------:|---------------:|--------------:|------:|--------:|-------:|----------:|------------:|
| 'Blake3 default'       | 4        |        44.67 ns |       1.641 ns |      0.090 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 4        |        64.41 ns |       2.404 ns |      0.132 ns |  1.44 |    0.00 |      - |         - |          NA |
| Blake2Fast             | 4        |        89.29 ns |       1.963 ns |      0.108 ns |  2.00 |    0.00 | 0.0105 |      88 B |          NA |
| SHA256                 | 4        |       541.90 ns |       7.958 ns |      0.436 ns | 12.13 |    0.02 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 100      |        87.66 ns |       1.475 ns |      0.081 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 100      |       121.40 ns |       2.154 ns |      0.118 ns |  1.38 |    0.00 |      - |         - |          NA |
| Blake2Fast             | 100      |        89.26 ns |       0.779 ns |      0.043 ns |  1.02 |    0.00 | 0.0105 |      88 B |          NA |
| SHA256                 | 100      |       515.60 ns |      11.162 ns |      0.612 ns |  5.88 |    0.01 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 1000     |       713.14 ns |       6.062 ns |      0.332 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 1000     |       926.47 ns |      21.438 ns |      1.175 ns |  1.30 |    0.00 |      - |         - |          NA |
| Blake2Fast             | 1000     |       622.82 ns |      17.547 ns |      0.962 ns |  0.87 |    0.00 | 0.0105 |      88 B |          NA |
| SHA256                 | 1000     |       744.63 ns |      37.395 ns |      2.050 ns |  1.04 |    0.00 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 10000    |     3,883.87 ns |     151.870 ns |      8.325 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 10000    |     5,767.44 ns |     131.814 ns |      7.225 ns |  1.48 |    0.00 |      - |         - |          NA |
| Blake2Fast             | 10000    |     6,108.90 ns |     179.864 ns |      9.859 ns |  1.57 |    0.00 | 0.0076 |      88 B |          NA |
| SHA256                 | 10000    |     3,376.81 ns |      74.865 ns |      4.104 ns |  0.87 |    0.00 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 65536    |    18,152.35 ns |     355.751 ns |     19.500 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 65536    |    32,465.43 ns |     398.326 ns |     21.834 ns |  1.79 |    0.00 |      - |         - |          NA |
| Blake2Fast             | 65536    |    39,430.26 ns |     144.099 ns |      7.899 ns |  2.17 |    0.00 |      - |      88 B |          NA |
| SHA256                 | 65536    |    19,389.06 ns |      68.066 ns |      3.731 ns |  1.07 |    0.00 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 100000   |    28,043.22 ns |     597.920 ns |     32.774 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 100000   |    49,088.69 ns |   3,240.177 ns |    177.605 ns |  1.75 |    0.01 |      - |         - |          NA |
| Blake2Fast             | 100000   |    60,285.35 ns |   5,822.481 ns |    319.150 ns |  2.15 |    0.01 |      - |      88 B |          NA |
| SHA256                 | 100000   |    29,253.10 ns |     186.423 ns |     10.218 ns |  1.04 |    0.00 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 131072   |    35,604.15 ns |     775.197 ns |     42.491 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 131072   |    64,239.11 ns |   1,201.206 ns |     65.842 ns |  1.80 |    0.00 |      - |         - |          NA |
| Blake2Fast             | 131072   |    78,912.86 ns |   2,207.408 ns |    120.995 ns |  2.22 |    0.00 |      - |      88 B |          NA |
| SHA256                 | 131072   |    38,321.82 ns |     187.396 ns |     10.272 ns |  1.08 |    0.00 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 262144   |    69,917.79 ns |     909.618 ns |     49.859 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 262144   |   128,019.59 ns |   1,644.207 ns |     90.125 ns |  1.83 |    0.00 |      - |         - |          NA |
| Blake2Fast             | 262144   |   157,855.76 ns |   2,840.068 ns |    155.674 ns |  2.26 |    0.00 |      - |      88 B |          NA |
| SHA256                 | 262144   |    76,056.45 ns |     512.571 ns |     28.096 ns |  1.09 |    0.00 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 524288   |   139,652.45 ns |   3,945.124 ns |    216.246 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 524288   |   254,797.95 ns |   8,053.974 ns |    441.465 ns |  1.82 |    0.00 |      - |         - |          NA |
| Blake2Fast             | 524288   |   316,332.21 ns |   6,113.084 ns |    335.079 ns |  2.27 |    0.00 |      - |      88 B |          NA |
| SHA256                 | 524288   |   151,501.97 ns |     531.313 ns |     29.123 ns |  1.08 |    0.00 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 1000000  |   266,951.22 ns |   3,457.931 ns |    189.541 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 1000000  |   486,563.71 ns |  27,807.786 ns |  1,524.239 ns |  1.82 |    0.01 |      - |         - |          NA |
| Blake2Fast             | 1000000  |   601,255.21 ns |  13,130.472 ns |    719.725 ns |  2.25 |    0.00 |      - |      88 B |          NA |
| SHA256                 | 1000000  |   288,380.43 ns |   1,265.974 ns |     69.392 ns |  1.08 |    0.00 |      - |         - |          NA |
|                        |          |                 |                |               |       |         |        |           |             |
| 'Blake3 default'       | 10000000 | 2,663,333.12 ns |  10,416.829 ns |    570.982 ns |  1.00 |    0.00 |      - |         - |          NA |
| 'Blake3 managed (ext)' | 10000000 | 4,869,908.96 ns | 351,064.362 ns | 19,243.022 ns |  1.83 |    0.01 |      - |         - |          NA |
| Blake2Fast             | 10000000 | 6,030,131.84 ns | 354,937.968 ns | 19,455.348 ns |  2.26 |    0.01 |      - |      88 B |          NA |
| SHA256                 | 10000000 | 2,879,548.94 ns |  16,276.454 ns |    892.167 ns |  1.08 |    0.00 |      - |         - |          NA |

## Explicit parallel hashing (`Hasher.UpdateWithJoin`)

Both implementations create, update, finalize and dispose one hasher per operation.
The input size at which parallel hashing pays off depends on the CPU and available cores.

### AMD Ryzen 9 9950X (x64)

| Method                   | N        | Mean      | Error      | StdDev    | Ratio | RatioSD | Gen0   | Code Size | Allocated | Alloc Ratio |
|------------------------- |--------- |----------:|-----------:|----------:|------:|--------:|-------:|----------:|----------:|------------:|
| 'Blake3 parallel'        | 524288   |  16.20 μs |   3.924 μs |  0.215 μs |  1.00 |    0.00 | 0.1526 |  84,181 B |    2864 B |        1.00 |
| 'Blake3 native parallel' | 524288   |  24.97 μs |  59.069 μs |  3.238 μs |  1.54 |    0.17 |      - |     427 B |         - |        0.00 |
|                          |          |           |            |           |       |         |        |           |           |             |
| 'Blake3 parallel'        | 1000000  |  18.90 μs |  18.332 μs |  1.005 μs |  1.00 |    0.00 | 0.2441 |  57,705 B |    4536 B |        1.00 |
| 'Blake3 native parallel' | 1000000  | 220.38 μs | 600.683 μs | 32.925 μs | 11.68 |    1.60 |      - |     427 B |         - |        0.00 |
|                          |          |           |            |           |       |         |        |           |           |             |
| 'Blake3 parallel'        | 10000000 |  83.03 μs |  18.093 μs |  0.992 μs |  1.00 |    0.00 | 0.3662 |  71,908 B |    7364 B |        1.00 |
| 'Blake3 native parallel' | 10000000 | 191.44 μs | 142.239 μs |  7.797 μs |  2.31 |    0.08 |      - |     427 B |         - |        0.00 |

### Apple M4 Pro (ARM64)

| Method                   | N        | Mean      | Error      | StdDev   | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------- |--------- |----------:|-----------:|---------:|------:|--------:|-------:|----------:|------------:|
| 'Blake3 parallel'        | 524288   |  37.71 μs |   0.573 μs | 0.031 μs |  1.00 |    0.00 | 0.3662 |    3052 B |        1.00 |
| 'Blake3 native parallel' | 524288   |  75.08 μs |   2.759 μs | 0.151 μs |  1.99 |    0.00 |      - |         - |        0.00 |
|                          |          |           |            |          |       |         |        |           |             |
| 'Blake3 parallel'        | 1000000  |  58.83 μs |   2.954 μs | 0.162 μs |  1.00 |    0.00 | 0.4883 |    4489 B |        1.00 |
| 'Blake3 native parallel' | 1000000  | 248.91 μs | 106.464 μs | 5.836 μs |  4.23 |    0.09 |      - |         - |        0.00 |
|                          |          |           |            |          |       |         |        |           |             |
| 'Blake3 parallel'        | 10000000 | 325.82 μs |   3.966 μs | 0.217 μs |  1.00 |    0.00 | 0.4883 |    4591 B |        1.00 |
| 'Blake3 native parallel' | 10000000 | 623.91 μs |  28.901 μs | 1.584 μs |  1.91 |    0.00 |      - |         - |        0.00 |

## 3.1 API benchmarks

These measurements use `aebcfb9` and BLAKE3 1.8.9 on the two machines above. Each cell reports
the mean for one operation. Managed allocations were identical across architectures.
BenchmarkDotNet does not count native heap allocations.

### One-shot keyed hashing and key derivation

`KeyedHashBenchmarks` uses a fixed 32-byte key or a short context string. Neither implementation
allocated managed memory in these cases.

| Operation | Input | x64 managed | x64 native | ARM64 managed | ARM64 native |
|---|---:|---:|---:|---:|---:|
| `HashKeyed` | 64 B | 49.15 ns | 58.92 ns | 46.18 ns | 54.80 ns |
| `DeriveKey` | 64 B | 146.49 ns | 161.06 ns | 101.76 ns | 121.47 ns |
| `HashKeyed` | 1,025 B | 1,273.45 ns | 1,133.31 ns | 774.11 ns | 790.18 ns |
| `DeriveKey` | 1,025 B | 1,197.15 ns | 1,227.25 ns | 844.47 ns | 855.10 ns |
| `HashKeyed` | 64 KiB | 5,180.56 ns | 5,159.20 ns | 17,429.91 ns | 24,925.92 ns |
| `DeriveKey` | 64 KiB | 5,281.86 ns | 5,188.04 ns | 17,536.75 ns | 25,031.22 ns |

### Cloning and byte counts

`HasherCloneBenchmarks` copies a hasher, reads `BytesProcessed` on the copy, then disposes it.
Hashing the prefix is outside the measurement. Each managed clone allocated 64 B; the native
wrapper allocated no managed memory.

| Operation | Input | x64 managed | x64 native | ARM64 managed | ARM64 native |
|---|---:|---:|---:|---:|---:|
| `Clone` + count | 64 B | 15.54 ns | 38.80 ns | 13.94 ns | 34.89 ns |
| `Clone` + count | 64 KiB | 36.15 ns | 40.73 ns | 42.71 ns | 36.06 ns |

### Hexadecimal text

`HashTextBenchmarks` measures the implementation shared by both packages. The digest and
input string are prepared before timing. `TryFormat` writes into a reusable 64-character buffer.

| Operation | x64 | ARM64 | Allocated |
|---|---:|---:|---:|
| `ToString()` | 21.05 ns | 21.11 ns | 152 B |
| `TryFormat` | 13.94 ns | 15.98 ns | 0 B |
| `Parse(string)` | 25.01 ns | 27.03 ns | 0 B |
| `TryParse(ReadOnlySpan<char>)` | 27.10 ns | 25.09 ns | 0 B |

### Stream hashing

`StreamHashingBenchmarks` rewinds and hashes a reusable `MemoryStream` whose asynchronous
reads complete synchronously. These results exclude file I/O and do not predict the cost of
waiting for a stream. The managed package allocated 64 B per operation; the native wrapper
allocated no managed memory.

| Operation | Input | x64 managed | x64 native | ARM64 managed | ARM64 native |
|---|---:|---:|---:|---:|---:|
| `Hash` | 1 KiB | 1.536 μs | 1.397 μs | 1.263 μs | 1.013 μs |
| `HashAsync` | 1 KiB | 1.534 μs | 1.389 μs | 1.267 μs | 1.074 μs |
| `Hash` | 64 KiB | 11.173 μs | 5.915 μs | 21.251 μs | 26.273 μs |
| `HashAsync` | 64 KiB | 11.289 μs | 6.159 μs | 21.260 μs | 26.679 μs |
| `Hash` | 1 MiB | 175.794 μs | 95.097 μs | 341.221 μs | 421.556 μs |
| `HashAsync` | 1 MiB | 185.776 μs | 95.938 μs | 338.803 μs | 423.632 μs |

To run just these cases from `src/Blake3.Benchmarks`:

```sh
dotnet run -c Release -- --filter '*KeyedHashBenchmarks*' '*HasherCloneBenchmarks*' '*HashTextBenchmarks*' '*StreamHashingBenchmarks*'
```
