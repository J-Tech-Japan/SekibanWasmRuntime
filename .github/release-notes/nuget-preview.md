# SekibanWasmRuntime 2.2.0

For embedded PostgreSQL views, install `Sekiban.Dcb.WasmRuntime.MaterializedView` 2.2.0.
Wasmtime now supports caller-owned linkers and in-memory modules. Guest environment
inheritance defaults to off. Pass only required values via `GuestEnvironmentVariables`.

Build standalone HTTP hosts with .NET 11 and Sekiban.Dcb 11.1.1.
The public packages include net11.0 and net10.0 assets.

- `Sekiban.Dcb.WasmRuntime` 2.2.0
- `Sekiban.Dcb.WasmRuntime.Remote` 2.2.0
- `Sekiban.Dcb.WasmRuntime.Wasmtime` 2.2.0
- `Sekiban.Dcb.WasmRuntime.Aspire` 2.2.0

When upgrading from the previous release, align all direct DCB references with 11.1.1.
No event data migration is required. Orleans users should review the
[checkpoint consistency and bounded first-query guidance](https://github.com/J-Tech-Japan/Sekiban/releases/tag/dcb-v11.1.1).
The separately published runtime container remains at 1.0.0-preview.7.
The serialized API and WASM ABI are unchanged.
See the [migration notes](https://github.com/J-Tech-Japan/SekibanWasmRuntime/blob/v2.2.0/docs/release/migration-notes.md).

Publishing uses the protected `nuget-preview` environment and NuGet.org Trusted Publishing.
The Elastic License 2.0 hosted-service restrictions continue to apply.
