# Rust API comparison

[Back to the main README](../readme.md)

Both `Blake3` and `Blake3.Native` support the core hashing modes of the
[Rust `blake3` crate 1.8.9](https://docs.rs/blake3/1.8.9/blake3/). They expose the same
.NET hashing methods, not a one-to-one binding to every Rust function.

## Hashing and output

| Rust | Both .NET packages |
|---|---|
| `hash` | `Hasher.Hash(input)` returns a 32-byte `Hash`. `Hasher.Hash(input, output)` fills an arbitrary-length destination. |
| `keyed_hash` | Use `Hasher.NewKeyed(key)`, `Update(input)`, then `Finalize()`. There is no one-shot helper. |
| `derive_key` | Use `Hasher.NewDeriveKey(context)`, `Update(material)`, then `Finalize()`. Use `AsSpan()` for the resulting bytes. |
| `Hasher::new`, `Default` | `Hasher.New()`. Use the factory, not the parameterless constructor. |
| `new_keyed`, `new_derive_key` | `NewKeyed` takes a 32-byte key. `NewDeriveKey` accepts a string or UTF-8 bytes. |
| `update`, `update_rayon`, `reset` | `Update`, `UpdateWithJoin`, `Reset`. These return `void`, not a chainable hasher. |
| `update_reader`, `std::io::Write` | Feed buffers to `Update`, or wrap a stream in `Blake3Stream` for unkeyed hashing. No direct reader method on `Hasher`. |
| `finalize` | `Finalize()` returns the default digest. Finalizing does not consume or reset the hasher. |
| `finalize_xof`, `OutputReader::fill` | `Finalize(output)` starts at byte zero. `Finalize(offset, output)` reads at a specified byte offset. |
| `OutputReader::position`, `set_position`, `Read`, `Seek` | No stateful output reader. Track the offset in the caller and keep the hasher unchanged between reads. |
| `count`, `Clone` | `BytesProcessed` counts input bytes since construction or reset. `Clone()` creates an independent hasher with the same input so far. |
| `update_mmap`, `update_mmap_rayon` | No built-in memory-mapped file helpers. |

Use `using` to dispose each hasher once. The managed hasher is a reference type; the native
struct holds a pointer. Assigning a native hasher to another variable copies the handle, not
the underlying state. Use `Clone()` instead when the two copies need independent lifetimes.

## Digest representation

| Rust | Both .NET packages |
|---|---|
| `OUT_LEN` | `Hash.Size` (32 bytes). There are no public equivalents of `KEY_LEN`, `BLOCK_LEN` or `CHUNK_LEN`. |
| `Hash::as_bytes`, `as_slice` | `AsSpan()` exposes a writable span over the digest. |
| `from_bytes`, `from_slice` | `Hash.FromBytes(bytes)` or `CopyFromBytes(bytes)` on an existing hash. Invalid lengths throw. |
| `to_hex`, `Display` | `ToString()` returns lowercase hexadecimal. |
| `from_hex`, `FromStr` | No dedicated parser. Use `Hash.FromBytes(Convert.FromHexString(text))`. |
| Hash equality | `Equals` and `==` compare two `Hash` values in fixed time. |

Neither package exposes Rust's [low-level tree APIs](https://docs.rs/blake3/1.8.9/blake3/hazmat/)
or its optional Rust trait integrations (`serde`, `zeroize`, `traits-preview`).
`Blake3HashAlgorithm` derives from .NET's `HashAlgorithm` instead.

## Verification

The [public API test](../src/Blake3.Tests/ManagedPackageTests.cs) compares declared public
`Hasher` method and constructor signatures across the two packages. The
[vector tests](../src/Blake3.Tests/ManagedHasherTests.cs) check each implementation against the
[official test vectors](https://github.com/BLAKE3-team/BLAKE3/blob/1.8.9/test_vectors/test_vectors.json)
for regular hashing, keyed hashing, key derivation and extended output. These checks cover
hashing behavior, not identical type semantics or exception types.
