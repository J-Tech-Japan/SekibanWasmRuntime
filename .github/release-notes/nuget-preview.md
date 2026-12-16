# SekibanWasmRuntime 2.0.0

Build standalone HTTP hosts with .NET 11 and Sekiban.Dcb 11.0.1.
The public packages include net11.0 and net10.0 assets.

- `Sekiban.Dcb.WasmRuntime` 2.0.0
- `Sekiban.Dcb.WasmRuntime.Remote` 2.0.0
- `Sekiban.Dcb.WasmRuntime.Wasmtime` 2.0.0
- `Sekiban.Dcb.WasmRuntime.Aspire` 2.0.0

Recompile host code for direct returns and exceptions in ManifestMultiProjectorTypes
and WasmProjectionActorHost. Update the host's DCB dependencies together.
The serialized API and WASM ABI are unchanged.
See the [migration notes](https://github.com/J-Tech-Japan/SekibanWasmRuntime/blob/v2.0.0/docs/release/migration-notes.md).

Publishing uses the protected `nuget-preview` environment and NuGet.org Trusted Publishing.
The Elastic License 2.0 hosted-service restrictions continue to apply.
