# Changelog

## Unreleased — Templates 2.8.0

- Add optional Lean proofs, executable fixtures and Wasmtime conformance checks to all three templates.
- Target DCB 11.3.0, SDK 11.0.101, Aspire 17.0.2 in the generated Weather app, Blood 0.0.30 and wasm-tools 1.264.0.

## Templates 2.7.0 and NetWasm Tool 0.1.0-preview.2

- Select `netwasm` (default), `dotnet` or `csharpc` for C# stock projections. The experimental compilers require separate WASI SDKs.
- Install the [projection tool](benchmarks/netwasm/Generator/README.md) from NuGet. Aspire Decider stays on NetWasm. Runtime and container remain at 2.4.0.

## Templates 2.6.0

- Add `sekiban-wasm-blood` with local snapshot replay on Runtime 2.4.0. The two C# templates remain available without Blood.
- Publish a [four-language stock benchmark](benchmarks/stock/README.md) with per-event verification and raw measurements.

## Runtime and image 2.4.0, Templates 2.5.0

- Use Wasmtime 51.0.2 from NuGet and build C# guests with NetWasm.Sdk 0.18.1.
- Provide the NetWasm wasm32 random seed import for standard and caller-owned
  linkers. See [migration notes](docs/release/migration-notes.md) for rollout order.

## Runtime and image 2.3.1, Templates 2.4.1

- Update the host, libraries, samples and both templates to Sekiban.Dcb 11.2.1.
- Pick up tag cache notifications after conditional appends, serialized commit
  cancellation handling and per-view failure isolation in the hosted worker.
- Pin the Aspire default and generated AppHost to Runtime Host 2.3.1.
  See the [migration notes](docs/release/migration-notes.md).

## Runtime and image 2.3.0, Templates 2.4.0

- Adopt Sekiban.Dcb 11.2.0 for the .NET host, libraries, samples and generated guests.
- Configure the Orleans store check interval, including zero to disable checks.
- Default Aspire and generated AppHosts to image 2.3.0. Review the
  [upgrade notes](docs/release/migration-notes.md) before rolling out.

## Runtime 2.2.0 and Templates 2.3.0

The `sekiban-wasm-decider` template pins the .NET 11 Runtime Host image
`ghcr.io/j-tech-japan/sekiban-wasm-runtime-host:2.2.0` for linux/amd64 and linux/arm64.
Existing projects can set `SAMPLE_RUNTIME_IMAGE_TAG=2.2.0` or explicitly
set `SekibanWasmRuntimeOptions.Tag` in the AppHost. Updating the template
does not rewrite generated projects. The in-process stock template runs without Docker.

For embedded PostgreSQL views, install `Sekiban.Dcb.WasmRuntime.MaterializedView` 2.2.0.
Wasmtime now supports caller-owned linkers and in-memory modules. Guest environment
inheritance defaults to off. Pass only required values via `GuestEnvironmentVariables`.

## Runtime 2.1.1 and Templates 2.2.1

- Adopt Sekiban.Dcb 11.1.1 across the runtime, samples and generated projects.
- See the [upgrade notes](docs/release/migration-notes.md) for checkpoint and cold-start behavior.

## Runtime 2.1.0 and Templates 2.2.0

- Target Sekiban.Dcb 11.1.0 across the runtime, sample and generated Decider.
- Forward read-only PostgreSQL executor capabilities when serializing concurrent materialized-view initialization.
- Keep .NET 11, NetWasm.Sdk 0.17.0 GC, Wasmtime 50.0.1 and the existing serialized ABI.
- Existing projects should [update their package references](docs/release/migration-notes.md).

## Templates 2.1.0

- Build the weather Decider with .NET 11, NetWasm.Sdk 0.17.0 GC and O3.
  Use Bash, Python 3 and wasm-tools 1.244.0. Docker is needed for the live smoke.
- Both templates use Sekiban.Dcb.WithoutResult 11.0.1 for their guests.
  Runtime NuGet packages stay at 2.0.0. Existing projects need a manual
  [migration](docs/templates/sekiban-wasm-decider.md#upgrading-an-existing-project).

## 2.0.0

- Build the .NET 11 host and runtime packages against Sekiban.Dcb 11.0.1.
  The four runtime packages also ship net10.0 assets for applications using DCB 11.
- **Breaking change for host code** — projection, serialization, snapshot and query
  methods on ManifestMultiProjectorTypes and WasmProjectionActorHost return
  values directly and throw on failures. Recompile callers and update error handling.
- Keep the serialized client contract, Wasmtime 50.0.1, NetWasm.Sdk 0.17.0 and
  the guest ABI. See [migration notes](docs/release/migration-notes.md#200).

## 1.0.0

- Use the .NET 11 SDK for the standalone build, HTTP host, Aspire AppHost,
  Dockerfile and generator. Install the ASP.NET Core 11 runtime on deployment
  machines. The public libraries provide both net11.0 and net10.0 assets.
- Install Sekiban.Dcb.WasmRuntime.Templates 1.0.0 for sekiban-wasm (local
  projection with NetWasm.Sdk 0.17.0 GC and O3) and sekiban-wasm-decider
  (Aspire and PostgreSQL). Existing generated projects require manual upgrades.
- Keep Wasmtime 50.0.1 and the serialized API. The NativeAOT WASI guest and
  independently published preview.7 container retain .NET 10.
  See [migration notes](docs/release/migration-notes.md).

## 1.0.0-preview.8

- The Wasmtime package now brings in Wasmtime 50.0.1 with RID-specific
  native assets. Remove stale native libraries when upgrading. Component
  extraction and WIT still require the Preview 2 shim. Core modules do not.
- The standalone build publishes the HTTP host with a NetWasm 0.17.0 O3 projection.
  Generated guests keep the previous 2 GiB linear memory limit.
  Use scripts/build-wasm.sh --native-aot for the previous weather output.
  SQLite startup now skips Postgres-only EF migration.
- NuGet targets DCB 10.24.2. The Aspire extension requires Aspire.Hosting
  13.6.5 and MessagePack 2.5.307. Update lower direct pins. The public
  container and published template are separate releases.

### Earlier development milestones for this release

- **SWR-G100:** Centrally managed `Sekiban.Dcb.*` dependencies and the
  `submodules/Sekiban` gitlink move to Sekiban.Dcb `10.24.2`, peeled commit
  `81a2c5988e46f02f9a921d215572b7b63b92adb0` (tag `dcb-v10.24.2`).
  `Microsoft.Orleans.*` stays `10.4.2`. Direct central pins that otherwise
  fail restore with NU1605 move to the 10.24.2 floor: `Microsoft.Data.Sqlite`,
  `Microsoft.EntityFrameworkCore.Relational`,
  `Microsoft.Extensions.DependencyInjection.Abstractions`,
  `Microsoft.Extensions.Logging.Abstractions`, and
  `Microsoft.Extensions.Options` from `10.0.5` to `10.0.15`.
  Of those, the three `Microsoft.Extensions.*` packages are direct
  dependencies of the public package `Sekiban.Dcb.WasmRuntime.Wasmtime`,
  so a consumer that pins any of those three below `10.0.15` fails restore
  with NU1605. Sqlite and EF Relational are host and in-repo pins, not
  dependencies of the public nupkgs. The 10.24.2 multi-projection grain
  fixes ship inside the library. This repository does not set
  `FirstQueryCatchUpMaxWaitMs`.
  No event-data migration. The SWR package line stays `1.0.0-preview.7`.
- **SWR-G101:** The runtime host sets `GrainCollectionOptions.ActivationTimeout`
  to 5 minutes by default so a large multi-projection snapshot restore can
  finish under Sekiban.Dcb 10.24.2. Override with a positive number of seconds
  in `Sekiban:Orleans:ActivationTimeoutSeconds` or
  `SEKIBAN_WASM_ORLEANS_ACTIVATION_TIMEOUT_SECONDS`; any other value stays
  300. `CollectionAge` stays 5 minutes. `FirstQueryCatchUpMaxWaitMs` stays
  unset. The SWR package line stays `1.0.0-preview.7`. Published `1.0.0-preview.7`
  artifacts do not include this default.
- **SWR-G102:** The working tree raises `Microsoft.AspNetCore.OpenApi`
  from `10.0.3` to `10.0.15`, which restores `Microsoft.OpenApi` `2.13.0`.
  The six projects that were restoring `MessagePack` `2.5.192` through
  `StreamJsonRpc` `2.22.23` take a direct `MessagePack` `2.5.307`
  reference. One of them is the public project
  `Sekiban.Dcb.WasmRuntime.Aspire`, so a pack of this working tree
  depends on `MessagePack` `2.5.307` and a consumer that pins a lower
  `MessagePack` fails restore with NU1605. Aspire stays `13.2.2`.
  `Aspire.Hosting` `13.2.2`, `Aspire.Hosting.AppHost` `13.2.0`, and
  `Aspire.Dashboard.Sdk.linux-arm64` `13.2.0` advisories remain.
  DCB stays `10.24.2` and Orleans stays `10.4.2`. The runtime host
  `Program.cs` is unchanged. The SWR package line stays
  `1.0.0-preview.7`. This describes the working tree, not the packages
  already published as `1.0.0-preview.7`.

## 1.0.0-preview.7

- **SWR-G089 / PR #296:** Retire the unpublished TypeScript host SDK package. TypeScript
  samples, release smoke, generator metadata, and CI now consume the published
  `@sekiban/dcb-core`, `@sekiban/dcb-domain`, and `@sekiban/dcb-client` `0.2.0`
  packages with `createSekibanExecutor` and registry-backed transport tests.
- **SWR-G092 / PR #298:** Extend the component WIT `apply-event` export with
  `event-tags`, pass the ordered tag list through
  `WasmtimeComponentProjectionInstance`, and forward it unchanged in the
  TypeScript guest. Advance the meeting-room domain pin to `681da42`
  (`@sekiban/dcb-domain@0.2.0`) with `TagProbeProjector` tag-fidelity evidence.
- **SWR-G093 / PR #301:** Align machine-readable runtime-host HTTP failure
  `code` values with the shared `@sekiban/dcb-client` `FAILURE_KINDS` spelling
  (`timeout`, `unknown_outcome`, `projection_unavailable`).
- **SWR-G095 / PR #305:** Add the explicit
  `Sekiban:MaterializedView:InitializationMode` setting
  (`Sekiban__MaterializedView__InitializationMode`; `VerifyAndExecute` or
  `CreateOrEnsure`). Production stays `VerifyAndExecute`; only the dev AppHost,
  the decider template, and the cargo-sekiban AppHosts opt in to
  `CreateOrEnsure` for schema-less guests. The runtime host does not run MV DDL
  at startup. The configured `IServiceIdProvider` is now re-registered after
  storage registration, so the event store uses the configured ServiceId
  instead of `default`.
- **SWR-G096 / PR #306:** Re-pin TypeScript consumers to
  `@sekiban/dcb-core`, `@sekiban/dcb-domain`, and `@sekiban/dcb-client` `0.3.0`.
  The host does not emit `query_params_unsupported` and has no conditional-commit
  route.
- **SWR-G097 / PR #308:** Bump the e2e Playwright dependency to `1.64.1` so
  chromium installs on Ubuntu 26.04 runners.
- **DCB baseline 10.23.4:** Update every centrally managed `Sekiban.Dcb.*`
  package dependency, align `submodules/Sekiban` to tag `dcb-v10.23.4`, and
  raise `Microsoft.Orleans.*` to `10.3.1` plus `Microsoft.Extensions.*` to
  `10.0.5` for the DCB 10.23 transitive graph. No data or schema migration is
  required for 10.23.x. The local serialized-commit raw
  gate (SWR-G087 / F-007) remains fail-closed on explicit-`null` collection
  members despite the upstream 10.20.0+ presence gate.
- **GHCR runtime-host catch-up:** Move release-lane defaults and consumer docs
  to `ghcr.io/j-tech-japan/sekiban-wasm-runtime-host:1.0.0-preview.7` so the
  image lane matches the NuGet preview.7 package line after operator publish.

### Migration notes for 1.0.0-preview.7

- **ServiceId:** events are now written and read under the configured ServiceId
  (`SEKIBAN_SERVICE_ID`; the Aspire helper defaults to `sekiban-wasm-local`).
  Rows written by earlier previews under ServiceId `default` are not visible
  after upgrading. The host refuses `default` as its ServiceId at startup, so
  there is no compatibility switch: start from a fresh store, or re-key the
  existing rows to the configured ServiceId out of band before upgrading.
- **Materialized views:** a guest that does not return a schema contract needs
  `Sekiban__MaterializedView__InitializationMode=CreateOrEnsure` in local
  development. Production deployments keep the default `VerifyAndExecute` and
  provision MV tables and registry rows out of band.

## 1.0.0-preview.1

- Release status: GitHub Release notes, changelog content, dry-run evidence,
  compatibility evidence, and publish-gate documentation are prepared for the
  NuGet preview release. The actual GitHub Release and NuGet publish remain
  blocked until the `nuget-preview` protected environment and NuGet.org Trusted
  Publishing policy are confirmed in repository/package-owner settings.
- Established the initial public preview package baseline for:
  `Sekiban.Dcb.WasmRuntime`, `Sekiban.Dcb.WasmRuntime.Remote`, and
  `Sekiban.Dcb.WasmRuntime.Wasmtime`.
- Hardened the NuGet preview release workflow so readiness runs the serialized
  DCB contract baseline and real release publishes use NuGet.org Trusted
  Publishing instead of a long-lived NuGet API key.
- Added a local NuGet consumer smoke that restores and builds a generated
  project against locally packed preview packages before publication.
- Added a NuGet preview GitHub Release checklist and release notes template for
  release operators.
- Documented the preview version, changelog, migration-note, and compatibility
  evidence source-of-truth for release operators.
- Clarified that breaking public contract changes require migration guidance,
  compatibility evidence, and GitHub Release notes before publication.
- Added release readiness checks for package inspection, secret scanning,
  license and notice validation, public hygiene, artifact inventory, serialized
  DCB contract evidence, and whitespace validation.
