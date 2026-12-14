# StockDemo

Run a stock projection in-process with the .NET 11 SDK, Bash and wasm-tools
1.244.0 on Linux or macOS. Review the [NetWasm compiler terms](https://github.com/zion-sati/NetWasm/blob/main/docs/licensing.md)
before building or distributing your output.

```sh
bash run.sh
```

Expected final line: `{"quantity":6}`. The runner receives ten units, saves
state, restores it in a fresh instance and dispatches four units. To reduce
compilation parallelism use `RAYON_NUM_THREADS=2 bash run.sh`.

- Edit the trusted C# projection in Domain and the example events in Runner.
  This profile uses event payloads only. It does not supply tags or metadata.
- Generator uses SDK Roslyn during the build. NetWasm.Sdk 0.17.0 compiles the
  guest with GC and O3. Only the Wasmtime runtime is needed by the runner.
- To reuse the output, run
  `dotnet run -c Release --project Runner -- artifacts/projection.wasm`.

## Optional SQLite HTTP service

The console example keeps state in memory. To publish a .NET 10 HTTP host,
install the .NET 10 SDK alongside 11, then run these commands from this
directory with a new output path. The host binds to loopback by default.

```sh
git clone --depth 1 --branch v1.0.0-preview.8 https://github.com/J-Tech-Japan/SekibanWasmRuntime.git runtime
bash runtime/scripts/build-wasm.sh "$PWD/Domain/domain.json" "$PWD/standalone"
bash standalone/run.sh
```

See the [HTTP quickstart](https://github.com/J-Tech-Japan/SekibanWasmRuntime/blob/v1.0.0-preview.8/docs/quickstart.md#standalone-c-with-netwasm)
for the instance API and persistence boundaries.
