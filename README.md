# SekibanWasmRuntime

For embedded PostgreSQL views, install `Sekiban.Dcb.WasmRuntime.MaterializedView` 2.4.0.
Wasmtime now supports caller-owned linkers and in-memory modules. Guest environment
inheritance defaults to off. Pass only required values via `GuestEnvironmentVariables`.

Runtime for WASM on Sekiban. Enables language-agnostic event projections by running projector logic inside a Wasmtime sandbox, supporting both C# and Rust WASM modules.

## License

SekibanWasmRuntime is an independent runtime module distributed under the
[Elastic License 2.0](LICENSE). See [NOTICE](NOTICE) for third-party
attributions and [CONTRIBUTING.md](CONTRIBUTING.md) for how contributions are
licensed.

Sekiban itself remains available under the Apache License 2.0. The ELv2 license
in this repository applies to SekibanWasmRuntime, and does not change the
license terms for the upstream Sekiban packages or submodule.

ELv2 allows users to use, modify, redistribute, and self-host
SekibanWasmRuntime, including for internal company use. It does not allow
providing SekibanWasmRuntime to third parties as a hosted service, managed
service, SaaS, or similar offering that gives users access to a substantial set
of its features, unless a separate commercial license has been agreed with
J-Tech Japan.

## Check a generated Wasm projection with Lean

The [template source](docs/nuget/templates-package-readme.md) for 2.8.0 includes
optional Lean 4.37.1 models. Install elan and run `bash formal/verify.sh` in a
generated project. The C# and Blood inventory examples share fixtures and errors.
Weather uses its own tag model. All three check the compiled Wasm in Wasmtime,
including snapshot restoration. Normal builds do not require Lean.

## Replay inventory events in four languages

Try the [stock benchmark](benchmarks/stock/README.md) in Blood, Rust, C# or
Go. The same .NET host verifies snapshot recovery and every state transition.
Build just the languages you use. The [Blood template](docs/nuget/templates-package-readme.md#sekiban-wasm-blood)
in Templates 2.7.0 shares the benchmark guest and uses the C# stock runner.

## Run a standalone C# projection

With .NET SDKs 10 and 11 and wasm-tools 1.244.0 installed, run
`./scripts/build-wasm.sh` then `./artifacts/wasm/standalone/run.sh`.
The default build publishes a NetWasm GC O3 guest, a manifest and the
Wasmtime HTTP host together. See the [standalone quickstart](docs/quickstart.md#standalone-c-with-netwasm)
for the inventory example, user domains, packaging, compiler terms and the
legacy NativeAOT switch.

## Prerequisites for the broader samples

- [.NET 11 SDK](https://dotnet.microsoft.com/download)
- [Docker Desktop](https://docs.docker.com/get-docker/) (for Aspire emulators; also used for NativeAOT sample builds on macOS)
- [Rust toolchain](https://rustup.rs/) with `wasm32-wasip1` target (for Rust WASM build)

Install the Rust WASM target:

```bash
rustup target add wasm32-wasip1
```

## Project Structure

```
src/
├── lib/                               # Core WASM runtime libraries
│   ├── Sekiban.Dcb.WasmRuntime/       # Runtime abstractions
│   ├── Sekiban.Dcb.WasmRuntime.Remote/    # Remote runtime support
│   └── Sekiban.Dcb.WasmRuntime.Wasmtime/  # Wasmtime host integration
├── runtime/
│   └── Sekiban.Dcb.WasmRuntime.Host/  # Self-contained runtime host for containers
├── internalUsages/
│   ├── cs/                            # C# WASM example (Aspire + Blazor)
│   └── rust/                          # Rust WASM example (Aspire + Blazor)
├── wasm-projectors/
│   └── rust/                          # Rust WASM projector source
└── docker/
    └── sekiban-wasm-runtime/          # Docker compose stack for runtime + Postgres
```

See [src/internalUsages/README.md](src/internalUsages/README.md) for detailed architecture and comparison with the Sekiban reference implementation.

## NuGet Packages

> Looking for everything we publish — .NET, Rust, Swift, and the runtime
> container, plus what is still waiting on a credential? See
> [docs/public-packages.md](docs/public-packages.md).

The default SDK and HTTP host target .NET 11. NuGet includes net11.0 and net10.0 assets.

The target NuGet package line is `2.4.0`. <!-- release-lane: current-package-version -->
The current Sekiban.Dcb baseline is `11.3.0`. <!-- release-lane: current-dcb-version -->

| Package | Install when | Support tier |
| --- | --- | --- |
| `Sekiban.Dcb.WasmRuntime` | You need shared runtime contracts, projection abstractions, serialized command/query DTOs, and in-process client abstractions. | Runtime package. |
| `Sekiban.Dcb.WasmRuntime.Remote` | Your app talks to a remote serialized Sekiban DCB runtime over HTTP. The generic remote executor belongs to the runtime boundary. | Runtime package. |
| `Sekiban.Dcb.WasmRuntime.Wasmtime` | Your API/service process hosts WASM projections in-process with Wasmtime. | Runtime package with native Wasmtime assets. |

Package metadata and package README content are maintained in
[`docs/nuget/package-readme.md`](docs/nuget/package-readme.md). The same ELv2
usage boundary described above applies to all SekibanWasmRuntime packages.
The HTTP host in this source tree uses `Wasmtime` 51.0.2 from NuGet for
both managed bindings and RID-specific native libraries. Remove stale copies
of libwasmtime when upgrading and verify the published assets on each target.
Component extraction and WIT calls still require the separate Rust
`wasmtime_preview2_shim` from the pinned submodule. The runtime image includes
it. For an in-process deployment set `WASMTIME_PREVIEW2_SHIM_PATH` to its path.
Previously published packages retain their original dependency versions.

Preview version, changelog, migration-note, and release evidence rules are
defined in
[`docs/release/versioning-and-changelog.md`](docs/release/versioning-and-changelog.md),
with human release history in [`CHANGELOG.md`](CHANGELOG.md).
NuGet package release readiness comes first; later source/repository
publication is staged with
[`docs/release/code-repository-release-checklist.md`](docs/release/code-repository-release-checklist.md).
See [`docs/quickstart.md`](docs/quickstart.md) for package-specific quickstart
paths.
See [`docs/compatibility/sekiban-as-a-service-boundary.md`](docs/compatibility/sekiban-as-a-service-boundary.md)
for the runtime-owned compatibility contract that downstream hosted-service
integrations can depend on.

## Quick Start

Start from the package that matches your runtime boundary:

- Core contracts only: install `Sekiban.Dcb.WasmRuntime`.
- HTTP client/runtime split: install `Sekiban.Dcb.WasmRuntime.Remote` in the
  client that calls serialized endpoints.
- In-process projection host: install `Sekiban.Dcb.WasmRuntime.Wasmtime` in the
  service that loads WASM projection modules.

```bash
dotnet add package Sekiban.Dcb.WasmRuntime --version 2.4.0
dotnet add package Sekiban.Dcb.WasmRuntime.Remote --version 2.4.0
dotnet add package Sekiban.Dcb.WasmRuntime.Wasmtime --version 2.4.0
```

Most applications install only the package for the boundary they own. SaaS
credential helpers are outside this runtime package split.

### C# WASM Example

```bash
# 1. Build the C# WASM module
./build/scripts/build-csharp-wasm.sh

# 2. Start the Aspire-orchestrated system
dotnet run --project src/internalUsages/cs/SekibanWasm.Cs.AppHost
```

### Rust WASM Example

```bash
# 1. Build the Rust WASM module
./build/scripts/build-rust-wasm.sh

# 2. Start the Aspire-orchestrated system
dotnet run --project src/internalUsages/rust/SekibanWasm.Rust.AppHost
```

### Rust Generic Runtime Example

```bash
# 1. Build the Rust WASM module
./build/scripts/build-rust-wasm.sh

# 2. Start the generic runtime host + Rust ClientApi/Web stack
dotnet run --project src/internalUsages/rust/SekibanWasm.Rust.GenericAppHost
```

### Sample WASM Modules

Primary sample WASM modules are generated from source and are not tracked in git:

```bash
./scripts/build-samples-wasm.sh --primary
```

The primary supported samples are C# and Rust:

- C#: `src/samples/Sekiban.Dcb.Orleans.Decider.Wasm`
- Rust: `src/samples/Sekiban.Dcb.Orleans.Decider.Wasm.Rs`

Go, MoonBit, TypeScript, and Swift samples are experimental/reference until their
builds are promoted to the same CI-gated support tier.

For the full sample path, including prerequisites and the generic runtime host,
see [`docs/quickstart.md`](docs/quickstart.md).

### Generic Runtime Container

The local runtime container is an OSS local backend host (not Sekiban Cloud):
provide a WASM module, a runtime manifest, and an external Event DB connection,
then run the serialized Sekiban runtime without hosting Orleans manually. Event
persistence is external (Postgres by default) while Orleans clustering, grain
storage, and streams run in-memory inside the container.

```bash
# 1. Put your Weather module here
cp src/internalUsages/cs/modules/csharp-weather.wasm docker/sekiban-wasm-runtime/modules/weather.wasm

# 2. Start runtime + postgres
cd docker/sekiban-wasm-runtime
docker compose up --build
```

A stable image is also published to GitHub Container Registry, so you can run
the runtime without building from source:

```bash
docker pull ghcr.io/j-tech-japan/sekiban-wasm-runtime-host:2.4.0
```

The target runtime-host tag is `2.4.0`. <!-- release-lane: current-runtime-image-version -->

The image is published by the
[`release-ghcr-image-preview`](.github/workflows/release-ghcr-image-preview.yml)
workflow on its own runtime-host image release lane (a `runtime-host-v*` tag or
manual dispatch), **separate from and independently releasable from NuGet
publishing**. See
[`docs/release/ghcr-image-preview.md`](docs/release/ghcr-image-preview.md) for
the release lanes, publish procedure, tagging policy, and source-commit
traceability.

See [docker/sekiban-wasm-runtime/README.md](docker/sekiban-wasm-runtime/README.md)
for the public local runtime container contract: provided/non-goal behavior,
ports, volumes, required and optional environment variables, storage-provider
configuration, a minimal `docker run` example, and how to pull and run the
published GHCR image (including switching compose from `build:` to `image:`).
Docker is the first-class local engine; Podman is an OCI compatibility target;
Apple container and Windows container are future targets.

For sizing the container, see
[`docs/runtime-memory-profiles.md`](docs/runtime-memory-profiles.md) — small /
standard / large memory profiles and how `SEKIBAN_PROJECTION_MODE`,
`SEKIBAN_WASM_POOL_SIZE`, and `/api/sekiban/memory-stats` affect memory use.

## Testing

```bash
# Run all tests
dotnet test src/SekibanWasmRuntime.ci.slnx

# Run E2E smoke tests (builds WASM modules + runs tests)
./build/scripts/run-e2e.sh
```

## Execution Models

SekibanWasmRuntime supports two execution models for WASM projections:

### Local (In-Process) Execution

The default mode. The API service hosts both Orleans grains and the Wasmtime projection runtime in the same process. Commands are committed and tag states are read locally via `ISerializedSekibanDcbExecutor`.

```
Client -> API Service (Orleans + WasmProjectionRuntime)
                |
                +-> PostgreSQL (event store)
```

Use `InProcSerializedDcbClient` for this mode. It delegates directly to `ISerializedSekibanDcbExecutor` without HTTP overhead.

### Remote (HTTP) Execution

For scenarios where the WASM client runs in a separate process (e.g., browser-side Blazor WASM). The client sends serialized commit requests over HTTP to the API service's serialized endpoints.

```
WASM Client -> HTTP -> API Service (/api/sekiban/serialized/*)
                            |
                            +-> ISerializedSekibanDcbExecutor
                            +-> PostgreSQL (event store)
```

Use `HttpSerializedDcbClient` for this mode. It calls the API service's serialized endpoints:
- `POST /api/sekiban/serialized/tag-state` - Get the current tag state
- `POST /api/sekiban/serialized/commit` - Commit serialized events with consistency tags

Both modes implement `ISerializedDcbClient`, so application code is transport-agnostic.

For higher-level application code, the repository now also provides common executor abstractions:

- C#: `ISekibanWasmExecutor`, `ISekibanCommandCommitRequestBuilder`, `ISerializedQueryClient`
- Rust: `sekiban-executor::HttpSekibanExecutor`, `SekibanExecutor`, `SekibanCommandCommitRequestBuilder`

## Submodules

This repository uses git submodules. Initialize them after cloning:

```bash
git submodule update --init --recursive
```
