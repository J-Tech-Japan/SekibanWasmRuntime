# SekibanWasmRuntime 2.4.0

The runtime targets .NET 11 and Sekiban.Dcb 11.2.1. Libraries include net10.0 and net11.0 assets.
The serialized API and WASM ABI are unchanged.

- `Sekiban.Dcb.WasmRuntime` 2.4.0
- `Sekiban.Dcb.WasmRuntime.Remote` 2.4.0
- `Sekiban.Dcb.WasmRuntime.Wasmtime` 2.4.0
- `Sekiban.Dcb.WasmRuntime.Aspire` 2.4.0
- `Sekiban.Dcb.WasmRuntime.MaterializedView` 2.4.0

Upgrade the host before deploying NetWasm.Sdk 0.18.1 guests. The standard
linker and DefineSekibanImports provide the new random seed import.
Use the matching Wasmtime 51.0.2 native assets. Rebuild existing guests
to pick up compiler fixes. Aspire uses the matching stable Runtime Host
image unless an explicit tag is supplied.
See the [migration notes](https://github.com/J-Tech-Japan/SekibanWasmRuntime/blob/v2.4.0/docs/release/migration-notes.md).

Publishing uses the protected `nuget-preview` environment and NuGet.org Trusted Publishing.

The Elastic License 2.0 hosted-service restrictions continue to apply.
