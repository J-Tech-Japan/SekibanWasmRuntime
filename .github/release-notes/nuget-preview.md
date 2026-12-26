# SekibanWasmRuntime 2.3.1

The runtime targets .NET 11 and Sekiban.Dcb 11.2.1. Libraries include net10.0 and net11.0 assets.
The serialized API and WASM ABI are unchanged.

- `Sekiban.Dcb.WasmRuntime` 2.3.1
- `Sekiban.Dcb.WasmRuntime.Remote` 2.3.1
- `Sekiban.Dcb.WasmRuntime.Wasmtime` 2.3.1
- `Sekiban.Dcb.WasmRuntime.Aspire` 2.3.1
- `Sekiban.Dcb.WasmRuntime.MaterializedView` 2.3.1

This patch fixes stale cached tag state after conditional appends and keeps
serialized commit notifications running after cancellation following a write.
The hosted materialized view worker isolates failures by view. Monitor each
view and restart the host to resume a stopped view. No event migration is needed.
Upgrade Orleans silos together. Aspire uses the matching stable host image
unless a tag is specified explicitly.
See the [DCB changes](https://github.com/J-Tech-Japan/Sekiban/releases/tag/dcb-v11.2.1) and
[migration notes](https://github.com/J-Tech-Japan/SekibanWasmRuntime/blob/v2.3.1/docs/release/migration-notes.md).

Publishing uses the protected `nuget-preview` environment and NuGet.org Trusted Publishing.

The Elastic License 2.0 hosted-service restrictions continue to apply.
