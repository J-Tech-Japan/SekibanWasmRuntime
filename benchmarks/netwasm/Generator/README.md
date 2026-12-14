# Sekiban NetWasm local preview

Generate a payload-only projection from trusted C# source. This tool requires
a .NET 10 runtime. Install the .NET 11 SDK (tested with 11.0.100) and put
wasm-tools 1.244.0 on PATH to build the Wasm. The generated project restores
NetWasm.Sdk 0.17.0 and Sekiban.Dcb.WithoutResult 10.24.2 from NuGet. The guest keeps the 2 GiB linear memory limit. Check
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
