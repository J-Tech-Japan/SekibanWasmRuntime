# Replay the same stock events in Blood, Rust, C# and Go

One [Wasmtime host](host/Program.cs) loads one core Wasm module per process.
Each guest tracks one item's quantity. A Received event adds the quantity
in its UTF-8 JSON payload. Dispatched subtracts it. Try the [Blood
implementation](blood/lib.blood) or compare [Rust](rust/lib.rs),
[Go](go/main.go) and the [C# model](../netwasm/Profiles/Stock).

## Run it

From this directory on macOS or Linux, install .NET 11 SDK, Bash,
Python 3.9+, wasm-tools and the tools for the guests you select.
The host consumes Sekiban.Dcb.WasmRuntime.Wasmtime 2.4.0 from NuGet.
Empty MSBuild imports isolate it and the generated C# project from
repository-specific build and central package settings.

- **Blood** — unpack [0.0.26](https://github.com/anomalyco/blood/releases/tag/v0.0.26)
  with its standard library and put blood and wasm-ld (LLVM lld) on PATH.
  The [template](../../templates/Sekiban.Dcb.WasmRuntime.Templates/content/Sekiban.Dcb.WasmRuntime.Blood/README.md)
  shares this source and adapter. The adapter assumes a single i32 and
  a snapshot of at most 32 bytes. Update it before changing the state layout.
- **Rust** — rustup target add wasm32-unknown-unknown. Uses serde_json and LTO.
- **C#** — uses the stock template from the published 2.5.0 package in
  a temporary CLI home for repeatability. NetWasm.Sdk 0.18.1, NetWasm GC,
  O3 and WithoutResult 11.2.1. See the [compiler terms](https://github.com/zion-sati/NetWasm/blob/main/docs/licensing.md).
- **Go** — install Go, TinyGo and Binaryen. Set WASMOPT to the full
  wasm-opt path if needed. Uses encoding/json and a single instance per Store.

```bash
bash build.sh blood           # just one guest, including verification
bash build.sh rust go         # no Blood compiler required
bash build.sh                 # all four guests
python3 run.py                # all four, requires /usr/bin/time (GNU time on Linux)
```

The build strips custom sections and validates each guest. Verification
receives ten units, snapshots, restores into another Store, dispatches four
and expects six. It also checks i32 snapshot extremes and the running total
after every event in a batch. The input is trusted and keeps totals in range.
This is an in-memory read model with no database or command processing.

## Measurements

[108 observations and module hashes](results-2026-12-29.json) from the
December 29 host comparison, filtered to Runtime 2.4.0 / Wasmtime 51.0.2
and the four builds above. The original trial also interleaved a previous
host and an Oz build. The new script measures only these four and writes
out/results.json. Rebuilt modules matched the recorded SHA-256 hashes.

| Guest | Wasm bytes | 3,000 events/s¹ | 300,000 events/s¹ | 3,000,000 events/s¹ | Peak RSS (MiB) |
|---|---:|---:|---:|---:|---:|
| Rust | 82,429 | 1,210,751 | 1,003,201 | 1,544,743 | 81.7 |
| Blood | 72,393 | 1,232,539 | 1,000,164 | 1,526,040 | 82.5 |
| C# | 1,155,944 | 724,078 | 589,237 | 912,716 | 127.7 |
| Go (TinyGo) | 300,317 | 382,980 | 371,428 | 449,194 | 95.3 |

¹ Throughput in events per second for each workload size, median of nine
fresh processes. Apple M4 Max, macOS arm64, .NET 11.0.100 SDK, four Rayon
workers, Blood 0.0.26, wasm-ld 21, Rust 1.93.0, TinyGo 0.40.1, Go 1.23.4,
wasm-tools 1.226.0 and wasm-opt 132. Peak RSS includes the host and loading
for the three-million-event run. It is distinct from Wasm linear memory.

Each 3,000-event batch repeats receive, receive, dispatch with quantities
cycling from 1 to 17. One untimed warm-up precedes 1, 100 or 1,000 timed
batches on the same instance. Each batch adds 8,994. Timing includes the
host calls and guest JSON handling. Module load, input generation and
snapshot checks are outside the timed loop. Implementations use different
JSON libraries. Results apply to this workload and include run-to-run noise.
