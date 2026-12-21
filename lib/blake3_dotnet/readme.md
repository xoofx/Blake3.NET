# blake3_dotnet

BLAKE3 Rust libraries compiled to native and exposed as plain shared libraries.

## How to build?

Install [`rustup`](https://rustup.rs/) and run one of the `build-*` scripts from this directory
(e.g. `build-win-x64.ps1` or `build-linux-x64.sh`). Rustup selects the compiler pinned in
[`rust-toolchain.toml`](rust-toolchain.toml). The BLAKE3 version is pinned in [`Cargo.toml`](Cargo.toml).

The native workflow builds the runtime libraries under `build/<rid>/native/`. When refreshing
the package, take all three artifacts from the same workflow run and copy their RID directories
into `src/Blake3.Native/runtimes/` at the repository root.

Musl targets are supported via:
- `build-linux-musl-x64.sh` (`x86_64-unknown-linux-musl`)
- `build-linux-musl-arm64.sh` (`aarch64-unknown-linux-musl`)