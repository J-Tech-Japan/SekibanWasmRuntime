# Sekiban NetWasm Tool

```sh
dotnet tool install --global Sekiban.Dcb.WasmRuntime.NetWasm.Tool --version 0.1.0-preview.2
```

Start with the [stock example](https://github.com/J-Tech-Japan/SekibanWasmRuntime/tree/netwasm-tool-v0.1.0-preview.2/benchmarks/netwasm/Profiles/Stock).
From its directory, use `sekiban-netwasm domain.json projection ../stock-out --compiler netwasm --build`.


Generate a payload-only projection from trusted C# source. This tool requires
a .NET 11 runtime. Install the .NET 11 SDK (tested with 11.0.100) and put
wasm-tools 1.244.0 on PATH to build the Wasm. By default the generated project restores
NetWasm.Sdk 0.18.1 and Sekiban.Dcb.WithoutResult 11.2.1 from NuGet. The guest keeps the 2 GiB linear memory limit. Check
the SDK's build entitlement and applicable notices before building for
distribution. The tool does not bundle the NetWasm compiler.

From a directory containing domain.json and a Stock folder, run

```sh
sekiban-netwasm domain.json projection ../fresh-stock-build --build
```

Choose a new directory outside the source directory. Omit --build for source
generation only. The final stripped, validated core module for the Sekiban
host is projection.wasm in the new directory. The file under publish with
the Generated name is an intermediate component ABI build. Rebuild from a
fresh directory after changes. The project links original source files.

```json
{
  "Source": "Stock",
  "Namespace": "Demo.Stock",
  "Projection": "StockProjection",
  "Export": "StockProjection",
  "Models": [],
  "PayloadOnly": true
}
```

Only set PayloadOnly after reviewing the projection and all code it calls.
The preview supplies empty tags and placeholder metadata, domain types and
safe window. The generator rejects unsupported use of these parameters and
event access beyond Payload in the supported entry points. Its syntax checks
are conservative and cannot prove arbitrary C# behavior. Use trusted sources,
configuration, build paths, package feeds and tools only.

Use a flat source directory with direct top-level IEventPayload declarations.
Projection and Models are type names in matching files in the same namespace.
The projection supplies GenerateInitialPayload and Project. Only select
Owned for an exclusively owned, mutable state with an ApplyOwned(Event) method.
Select batch to include array input. Query additionally needs a QueryAdapter
source path relative to the config implementing the two query methods. Multi
also needs TagProjector and TagState type names and supports one concrete tag
payload with {} as its empty state. Profile names are lowercase. Each Store
hosts one selected projection. See the repository's benchmarks/netwasm/Profiles
for a complete example. This is an experimental tool and changes no runtime
defaults.

## Selecting a compiler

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

From the repository root, after configuring the chosen compiler, run e.g.

```sh
bash scripts/build-wasm.sh --compiler csharpc
dotnet run -c Release --project benchmarks/netwasm/Generator -- benchmarks/netwasm/Profiles/Stock/domain.json projection ../fresh-dotnet --compiler dotnet
```

The second command generates source only. Append `--build` to compile.
The locally packed tool accepts the same trailing options. The standalone
`--native-aot` route is separate. Use NetWasm for batch, query, multi and the
Aspire Decider. Its materialized-view host imports need separate verification.

To test all three packed stock variants, install both toolchains and run
`TEST_GUEST_COMPILERS=1 DOTNET_WASI_SDK_PATH=/path/to/sdk33 CSHARPC_WASI_SDK_PATH=/path/to/sdk27 bash scripts/templates/test-sekiban-wasm-decider.sh`.
