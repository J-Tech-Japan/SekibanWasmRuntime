# SekibanWasmRuntime 2.3.0

The runtime targets .NET 11 and Sekiban.Dcb 11.2.0. Libraries include net10.0 and net11.0 assets.
The serialized API and WASM ABI are unchanged.

- `Sekiban.Dcb.WasmRuntime` 2.3.0
- `Sekiban.Dcb.WasmRuntime.Remote` 2.3.0
- `Sekiban.Dcb.WasmRuntime.Wasmtime` 2.3.0
- `Sekiban.Dcb.WasmRuntime.Aspire` 2.3.0
- `Sekiban.Dcb.WasmRuntime.MaterializedView` 2.3.0

Aspire now selects the matching stable Runtime Host image by default. Existing explicit tags are preserved.
Orleans delivery checks can increase event store reads. Set
`Sekiban:MultiProjection:FallbackCheckIntervalSeconds` to tune the interval.
The default is 60 seconds and zero disables checks.
No event migration is required. Upgrade all silos before using the new rebuild operation.
See the [DCB changes](https://github.com/J-Tech-Japan/Sekiban/releases/tag/dcb-v11.2.0) and
[migration notes](https://github.com/J-Tech-Japan/SekibanWasmRuntime/blob/v2.3.0/docs/release/migration-notes.md).

Publishing uses the protected `nuget-preview` environment and NuGet.org Trusted Publishing.

The Elastic License 2.0 hosted-service restrictions continue to apply.
