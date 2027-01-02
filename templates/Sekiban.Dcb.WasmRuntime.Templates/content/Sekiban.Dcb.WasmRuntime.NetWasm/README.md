# StockDemo

Run a stock projection in-process with the .NET 11 SDK (11.0.101 or later in the 11.0 line), Bash and wasm-tools
1.264.0 on Linux or macOS. Review the [NetWasm compiler terms](https://github.com/zion-sati/NetWasm/blob/main/docs/licensing.md)
before building or distributing your output.

```sh
bash run.sh
```

Expected final line: `{"quantity":6}`. The runner receives ten units, saves
state, restores it in a fresh instance and dispatches four units. To reduce
compilation parallelism use `RAYON_NUM_THREADS=2 bash run.sh`.

- Edit the trusted C# projection in Domain and the example events in Runner.
  This profile uses event payloads only. It does not supply tags or metadata.
- Generator uses SDK Roslyn during the build. By default NetWasm.Sdk 0.18.1 compiles the
  guest with GC and O3. Only the Wasmtime runtime is needed by the runner.
- To reuse the output, run
  `dotnet run -c Release --project Runner -- artifacts/projection.wasm`.

## Guest compiler

This project was created with `--compiler SEKIBAN_GUEST_COMPILER`.
Override it per build with e.g. `bash run.sh --compiler dotnet`.

The default is `netwasm` (NetWasm GC). Two experimental options compile the same
payload-only C# projection and expose the scalar ABI directly. Both need
wasm-tools and the .NET 11 SDK. Set `WASI_SDK_PATH` to the extracted SDK root
for the selected compiler before building.

- `dotnet` uses the .NET 11 Mono WASI workload. Run
  `dotnet workload install wasi-experimental` and use WASI SDK 33. The Preview 1
  reactor depends on internal linker targets tested with .NET SDK 11.0.100.
- `csharpc` uses [csharpc 0.2.1-alpha](https://github.com/jonathanperis/csharpc/releases/tag/v0.2.1-alpha)
  on PATH with WASI SDK 27 and LLVM optimization level O3.

Tested on macOS arm64 with the stock records, switch and generated JSON context.
Check your own domain with the runner. Compiler support for other framework
APIs can vary. The hand-written LLVM benchmark uses different serialization
and does not predict the size or throughput of this generated guest.

## Optional SQLite HTTP service

The pinned HTTP quickstart below always builds with NetWasm.


The console example keeps state in memory. To publish a .NET 11 HTTP host,
run these commands from this
directory with a new output path. The host binds to loopback by default.

```sh
git clone --depth 1 --branch v2.4.0 https://github.com/J-Tech-Japan/SekibanWasmRuntime.git runtime
bash runtime/scripts/build-wasm.sh "$PWD/Domain/domain.json" "$PWD/standalone"
bash standalone/run.sh
```

See the [HTTP quickstart](https://github.com/J-Tech-Japan/SekibanWasmRuntime/blob/v2.4.0/docs/quickstart.md#standalone-c-with-netwasm)
for the instance API and persistence boundaries.

## Optional Lean verification

With [elan](https://lean-lang.org/install/) installed, run `bash formal/verify.sh`
from this directory. This checks the model, rebuilds the Wasm and compares live
and restored projections. See [formal/README.md](formal/README.md).
The model proves that equal receipt and dispatch cancel, dispatch within
stock leaves a nonnegative total, and replay splits at any checkpoint.
It uses mathematical integers. All 13 replay steps stay within signed i32.
Negative totals are possible because these are events, not commands.
Use `bash formal/verify.sh --compiler csharpc` to check a compiler override.
