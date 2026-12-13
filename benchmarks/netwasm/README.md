# NetWasm weather replay experiment

Run locally with `python3 benchmarks/netwasm/run.py` from the repository root.
For 1,024,000 timed updates per guest, add `--processes 1 --rounds 100`.
Run one benchmark at a time. Builds and JSON reports go under the ignored
`benchmarks/netwasm/artifacts` directory. Each report contains module hashes,
per-process peak RSS in bytes and per-round timings, state hashes and linear memory.

## Requirements

Use Linux or macOS, Python 3.9+, .NET SDK 10.0.401, and
[wasm-tools](https://github.com/bytecodealliance/wasm-tools) 1.244.0 on PATH.
The experiment restores [NetWasm.Sdk](https://github.com/zion-sati/NetWasm)
0.16.1 from NuGet. Check the compiler's [license](https://github.com/zion-sati/NetWasm/blob/main/docs/licensing.md)
before use. This project is outside the normal solution and release builds.

Initialize the pinned external/wasmtime-dotnet submodule. Build the baseline
component extraction shim with
`cargo build --release --locked --manifest-path external/wasmtime-dotnet/native/wasmtime-preview2-shim/Cargo.toml`
or point `WASMTIME_PREVIEW2_SHIM_PATH` to that library. Use a clean checkout.
The baseline is the checked-in `src/internalUsages/cs/modules/csharp-weather.wasm`
and rebuilding that file changes the comparison.

## What runs

Each trial starts a new .NET process with one Wasmtime store and one
`WasmtimePrimitiveProjectionInstance`. The default rotates four variants over
five trials. Each process seeds 256 forecasts, warms up with 10,240 updates,
mutates and restores a snapshot, then measures ten rounds of 10,240 updates.
Each round checks every location and temperature and compares the entire
serialized state against the baseline via SHA-256. A mismatch fails the run.

The guest links the existing WeatherForecastMultiProjection source. Only
creation and location updates are supported. This projector reads the payload
alone, so the adapter supplies empty metadata and tags and no domain services.
It uses source-generated JSON and skips the general dispatch registry, queries
and other projection types. It has no Orleans or Roslyn runtime dependency.
It is an experimental workload, unsuitable for hosting arbitrary guests.

The adapter in run.py targets the pinned SDK's scalar core module exports.
It adds Sekiban ABI names, forwards primitive arguments and invokes the
corresponding canonical post-return hooks. The host frees event buffers and
packed snapshot data via dealloc. The script validates the resulting module.
Recheck the adapter when upgrading the SDK.

## Reading the numbers

- Warm time is the median across timed rounds, including input formatting,
  host calls, JSON decoding and projection. Snapshotting, validation, loading,
  database access and networking are outside the timer.
- Final linear memory is the median capacity of the guest memory after replay.
  It includes runtime and allocator space. Live object size can be smaller.
- Peak RSS is the median process high-water mark from wait4. It includes .NET,
  Wasmtime compilation, native code and guest pages. It depends on the host CPU
  and allocation behavior. It cannot predict per-instance production memory.
- Compare the three NetWasm builds to study GC selection. The baseline includes
  a larger set of features, so the difference from that guest also reflects
  guest scope, dispatch, metadata handling, tooling and module size.

## Example measurements

Apple M4 Max, macOS arm64, .NET 10.0.401, Wasmtime 50.0.1, baseline SHA-256
`e41ce8a95c7c049301bfd464feede857471132d69fa66da3137439a5f631b7a3`.
All snapshots matched, including the separate million-update replay.

| Guest | Default warm ms / 10,240 | Final linear MiB | Peak RSS MiB | Long run final linear MiB |
| --- | ---: | ---: | ---: | ---: |
| Existing C# guest | 58.32 | 54.69 | 991.67 | 54.69 |
| Compact | 39.50 | 3.00 | 151.86 | 3.00 |
| NetWasm | 31.09 | 10.94 | 154.98 | 10.94 |
| NetWasmGen | 34.58 | 11.06 | 155.94 | 11.06 |

Compact used the least guest memory. NetWasm had the lowest median time on
this workload. These observations are local measurements, with no performance
threshold imposed on other machines.

### Artifact sizes

The runner measures the exact input file for each variant after timing. The
baseline file is a component containing multiple projectors. Each experimental
file is a standalone weather core module including its ABI adapter. The gzip
column uses Python gzip level 9 with mtime zero as a transfer-size estimate.
It excludes the .NET host, native runtime and any container layers.

| Guest | Wasm bytes | gzip bytes |
| --- | ---: | ---: |
| Existing C# guest | 35,946,329 | 7,964,674 |
| Compact | 921,183 | 245,395 |
| NetWasm | 925,297 | 247,470 |
| NetWasmGen | 933,604 | 249,798 |

The adapter adds 180 bytes to each pinned SDK output in this run. The size
difference from the baseline includes the reduced feature set. Compare builds
with identical exports before estimating savings for an existing application.

## Internal C# guest with NetWasm GC

Initialize both submodules (including submodules/Sekiban), then run
`python3 benchmarks/netwasm/run.py --full`. This compares only the checked-in
component and a NetWasm GC core module with all nine projection ABI functions.
Find the adapted module at `artifacts/Full/projection.wasm` and results in
`artifacts/full-5x10.json` for the default counts. The size comparison includes
the different module formats. It does not isolate the effect of GC.

A separate process checks each module before timing. It compares initial snapshots
for all eleven projector kinds, exercises the batch export directly, checks filtered
count and list queries, and compares mutation and snapshot restoration for weather
list, weather tag and room tag. Other tag transitions and invalid inputs are
outside this smoke test. The timed workload remains single-event weather updates.

Full links the internal guest source, including the AOT event registrations and
payload binder. The NETWASM_BENCHMARK build uses WIT entry points, skips the
unused projector and tag registries and supplies empty event metadata IDs and
sortable IDs. The current projectors use the event payload and the weather list
ignores the domain and safe window arguments. Recheck these assumptions before
changing any projector. This is an opt-in benchmark and does not establish
production compatibility or change the default artifact.

## .NET 11 and guest-owned weather state

Run `python3 benchmarks/netwasm/run.py --net11` with the .NET 11 SDK and runtime
installed. The local net11/global.json selects the SDK for this mode only.
The runner targets net11.0 and the guest entry assembly targets net11.0-netwasm.
Referenced domain and Wasmtime libraries still target net10.0. The standalone
module uses NetWasm GC regardless of the host runtime's garbage collector.

Compare the checked-in guest, Copy11 and Owned11 with the same .NET 11 runner.
Both new guests build from Full with all nine exports. Only Owned11 defines
OWNED_FORECASTS. Its weather list instance owns a dictionary created at
initialization or reconstructed from JSON. No prior object escapes to the
host. Each event updates that dictionary in place. Do not use ApplyOwned with
shared state or retained object snapshots. Ordinary Project calls keep their
copy semantics. The contract check also deletes a forecast, verifies the
filtered count and restores the previous JSON snapshot.

Use artifacts/Copy11/projection.wasm and artifacts/Owned11/projection.wasm
for other workloads. The default report is artifacts/net11-5x10.json.
