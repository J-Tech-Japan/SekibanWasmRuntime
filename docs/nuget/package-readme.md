# SekibanWasmRuntime Packages

For embedded PostgreSQL views, install `Sekiban.Dcb.WasmRuntime.MaterializedView` 2.2.0.
Wasmtime now supports caller-owned linkers and in-memory modules. Guest environment
inheritance defaults to off. Pass only required values via `GuestEnvironmentVariables`.

SekibanWasmRuntime provides packages for running Sekiban DCB projection
logic through WebAssembly contracts.

The standard host targets .NET 11. The NuGet packages include .NET 11 and .NET 10 assets.

The target package line is `2.2.0`. <!-- release-lane: current-package-version -->
The current Sekiban.Dcb baseline is `11.1.1`. <!-- release-lane: current-dcb-version -->

## Package Selection

Install `Sekiban.Dcb.WasmRuntime` when you need the shared runtime contracts,
projection abstractions, serialized command/query DTOs, and in-process client
abstractions.

Install `Sekiban.Dcb.WasmRuntime.Remote` when your application talks to a
remote serialized Sekiban DCB runtime over HTTP.

Install `Sekiban.Dcb.WasmRuntime.Wasmtime` when you host WASM projections
in-process with Wasmtime. Build new payload-only projections with the .NET 11 NetWasm template.

Install `Sekiban.Dcb.WasmRuntime.Aspire` when an Aspire AppHost should run the
public runtime container (`ghcr.io/j-tech-japan/sekiban-wasm-runtime-host`); its
`AddSekibanWasmRuntime` call wires the image, wasm/manifest bind mounts,
Postgres references, environment contract, endpoint, and health check. That
package ships its own README with the full options table.

### Wasmtime native dependencies

The Wasmtime host package uses `Wasmtime` 50.0.1 from NuGet for
both managed bindings and RID-specific native libraries. Remove stale copies
of libwasmtime when upgrading and verify the published assets on each target.
Component extraction and WIT calls still require the separate Rust
`wasmtime_preview2_shim` from the pinned submodule. The runtime image includes
it. For an in-process deployment set `WASMTIME_PREVIEW2_SHIM_PATH` to its path.
For a NetWasm core guest, reference Sekiban.Dcb.WasmRuntime.Wasmtime,
point DefaultModulePath at the adapted projection.wasm and use its export name.
Set WasmtimeHostOptions.MaxPooledInstancesPerProjector to 0 when hosting
these generated projections. Each instance must start with its domain's
initial payload, which may differ from an empty JSON object.
No component shim or compiler is needed for that path. The base package
contains shared contracts. The compiler is a separate build dependency.

## Install

Install the packages:

```bash
dotnet add package Sekiban.Dcb.WasmRuntime --version 2.2.0
dotnet add package Sekiban.Dcb.WasmRuntime.Remote --version 2.2.0
dotnet add package Sekiban.Dcb.WasmRuntime.Wasmtime --version 2.2.0
dotnet add package Sekiban.Dcb.WasmRuntime.Aspire --version 2.2.0
```

Most applications install only the package for their runtime boundary. Use the
core package for shared contracts, add the remote package in HTTP clients, and
add the Wasmtime package in API services that host projection modules
in-process. Add the Aspire package in Aspire AppHost projects that run the
public runtime container.

Before publication, release readiness restores and builds a generated consumer
project against locally packed `.nupkg` files for this package matrix. That
smoke uses exact versions so broken package IDs, missing package files,
or invalid package dependency references fail before publishing. See
[`../quickstart.md`](../quickstart.md) for package selection guidance and
[`../release/nuget-preview-release.md`](../release/nuget-preview-release.md) for
the release gate.

## Minimal Usage

Core runtime consumers depend on `ISerializedDcbClient` so the application code
can use the same serialized DCB path for in-process and remote transports:

```csharp
using Sekiban.Dcb.WasmRuntime;

public sealed class ProjectionReader(ISerializedDcbClient client)
{
    public Task<ResultBoxes.ResultBox<Sekiban.Dcb.Tags.SerializableTagState>> ReadAsync(
        Sekiban.Dcb.Tags.TagStateId tagStateId) =>
        client.GetSerializableTagStateAsync(tagStateId);
}
```

Remote clients use `HttpSerializedDcbClient` with the serialized endpoint base
URL exposed by the API service:

```csharp
using System.Text.Json;
using Sekiban.Dcb.WasmRuntime;
using Sekiban.Dcb.WasmRuntime.Remote;

ISerializedDcbClient client = new HttpSerializedDcbClient(
    new HttpClient(),
    new SerializedDcbClientOptions { BaseUrl = "https://localhost:5001" },
    new JsonSerializerOptions(JsonSerializerDefaults.Web));
```

Wasmtime hosts register the in-process projection host and then enable the WASM
tag-state runtime after registering domain event types, JSON options, and a
`WasmProjectorRegistry`:

```csharp
using Sekiban.Dcb.WasmRuntime;
using Sekiban.Dcb.WasmRuntime.Wasmtime;

services.AddWasmtimeProjectionHost(options =>
{
    options.DefaultModulePath = "modules/projection.wasm";
});

services.AddWasmTagStateRuntime(options =>
{
    options.Mode = WasmRuntimeMode.Wasm;
});
```

## License

SekibanWasmRuntime is licensed under Elastic License 2.0. You may use, modify,
redistribute, and self-host SekibanWasmRuntime, including for internal company
use. You may not provide SekibanWasmRuntime to third parties as a hosted service,
managed service, SaaS, or similar offering that gives users access to a
substantial set of its features, unless a separate commercial license has been
agreed with J-Tech Japan.

Sekiban itself remains available under Apache License 2.0. The license for this
repository does not change upstream Sekiban package or submodule terms.

## Repository

Source, issue tracking, and release notes are maintained at
https://github.com/J-Tech-Japan/SekibanWasmRuntime.
