# SekibanWasmRuntime 2.1.0

Build standalone HTTP hosts with .NET 11 and Sekiban.Dcb 11.1.0.
The public packages include net11.0 and net10.0 assets.

- `Sekiban.Dcb.WasmRuntime` 2.1.0
- `Sekiban.Dcb.WasmRuntime.Remote` 2.1.0
- `Sekiban.Dcb.WasmRuntime.Wasmtime` 2.1.0
- `Sekiban.Dcb.WasmRuntime.Aspire` 2.1.0

When upgrading from 2.0.0, align all direct DCB references with 11.1.0.
No event data migration is required. Orleans users should review the
[checkpoint revision rollout guidance](https://github.com/J-Tech-Japan/Sekiban/releases/tag/dcb-v11.1.0).
The separately published runtime container remains at 1.0.0-preview.7.
The serialized API and WASM ABI are unchanged.
See the [migration notes](https://github.com/J-Tech-Japan/SekibanWasmRuntime/blob/v2.1.0/docs/release/migration-notes.md).

Publishing uses the protected `nuget-preview` environment and NuGet.org Trusted Publishing.
The Elastic License 2.0 hosted-service restrictions continue to apply.
