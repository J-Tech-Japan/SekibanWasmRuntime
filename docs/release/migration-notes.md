# Migration notes

## DCB 11.3.0 in this checkout

Rebuild C# guests after upgrading. Stored formats are unchanged. On Orleans,
idle materialized views now probe every 60 seconds by default and a failed
event-store read during multi-projection RefreshAsync now propagates an error.
See the [DCB changes](https://github.com/J-Tech-Japan/Sekiban/releases/tag/dcb-v11.3.0).
The published Runtime 2.4.0 image keeps its original dependencies.

## Runtime and image 2.4.0, Templates 2.5.0

Upgrade hosts before deploying rebuilt guests. Update Runtime references and
explicit Runtime Host image tags to 2.4.0. Remove stale native Wasmtime binaries
and deploy the matching managed and native files from Wasmtime NuGet 51.0.2.
Custom embedders using WasmtimeRuntime.DefineSekibanImports should remove any
duplicate definition of `cm32p2|netwasm:runtime/random@1::get-random-u64`.
This wasm32 import supplies a fresh 64-bit seed for randomized hashing.
Runtime 2.3.1 cannot instantiate a guest that requires this import by default.

Templates 2.5.0 use NetWasm.Sdk 0.18.1 with NetWasm GC. Existing projects
must update the guest SDK or generator template, rebuild and redeploy their
Wasm and manifest to pick up the [0.18 compiler fixes](https://github.com/zion-sati/NetWasm/releases/tag/v0.18.0).
The projection ABI and DCB 11.2.1 event format are unchanged.

## Runtime and image 2.3.1, Templates 2.4.1

Update direct DCB references to [11.2.1](https://github.com/J-Tech-Japan/Sekiban/releases/tag/dcb-v11.2.1)
and Runtime references to 2.3.1. No event migration is needed. Plan a coordinated
Orleans upgrade because mixed 11.2.0 and 11.2.1 silos have not been tested.
Templates 2.4.1 apply to new projects. Rebuild existing guests and manifests
after updating dependencies. Check explicit image overrides, including
`SAMPLE_RUNTIME_IMAGE_TAG`, since they take precedence over the new default.

Conditional appends now notify cached tag actors even on idempotent replay.
Cancellation after a serialized write no longer skips notification and publication.
Cancellation before the write still prevents it.

Monitor individual materialized views. A faulted view may be retrying, but a
view stopped by the hosted worker requires a host restart. Other views can
continue, so worker liveness alone cannot detect a stopped view. For Orleans
views keep `PollInterval` shorter than the grain collection age.

If using S3-compatible cold storage, verify support for conditional PutObject
with If-Match. Review UTC handling for SQLite and DynamoDB projection timestamps.

## Runtime and image 2.3.0, Templates 2.4.0

Align all DCB references with [11.2.0](https://github.com/J-Tech-Japan/Sekiban/releases/tag/dcb-v11.2.0).
Existing events need no migration. Rebuild generated guests and their manifests.
The new Aspire package defaults to Runtime Host 2.3.0 instead of preview.7.
Publish the matching GHCR image before rolling out that package or the templates.
Explicit Tag values and the generated SAMPLE_RUNTIME_IMAGE_TAG override still win.

### Orleans delivery checks

Set `Sekiban:MultiProjection:FallbackCheckIntervalSeconds` (environment form
`Sekiban__MultiProjection__FallbackCheckIntervalSeconds`) or the alias
`SEKIBAN_WASM_MULTIPROJECTION_FALLBACK_CHECK_INTERVAL_SECONDS`. The hierarchical
key takes precedence. Zero disables checks. Missing, malformed or negative
values use DCB's 60-second default. DCB randomizes the first tick and limits
very large intervals. An eligible check now reads the event store head even
while stream events arrive. Shorter intervals can increase read costs.

DCB's default safe window is 20 seconds. In addition, WasmProjectionActorHost
reports the same current and consistent positions. A later event can move
both positions past a missing event, so reducing the interval cannot guarantee
gap repair. Track FallbackChecks, FallbackRefreshes, FallbackAppliedEvents,
LastFallbackCheckTime and EventsSkippedBeforeSafeHead via Orleans grain status.
These counters and timestamps reset on activation.

### Repair and storage

Use one Orleans cluster per serviceId. Upgrade every silo before invoking
`IMultiProjectionGrain.RebuildFromEventsAsync()` for a confirmed gap.
Clear any projection fault first. The call starts a full replay after checkpoint
invalidation. Monitor IsCatchUpActive and CatchUpBatchesProcessed until it ends.
The HTTP host adds no remote rebuild endpoint. Custom grains can reject rebuilds.

A successful PersistStateAsync result alone does not prove external snapshot
durability. Custom IMultiProjectionStateStore.DeleteAsync implementations must
throw on failure and return false only when no record exists.

## Runtime 2.2.0 and Templates 2.3.0

The `sekiban-wasm-decider` template pins the .NET 11 Runtime Host image
`ghcr.io/j-tech-japan/sekiban-wasm-runtime-host:2.2.0` for linux/amd64 and linux/arm64.
Existing projects can set `SAMPLE_RUNTIME_IMAGE_TAG=2.2.0` or explicitly
set `SekibanWasmRuntimeOptions.Tag` in the AppHost. Updating the template
does not rewrite generated projects. The in-process stock template runs without Docker.

See the [embedding guide](../embedding.md). To restore prefix forwarding, set
`IncludeHostEnvironmentByPrefix = true`. Defaults cover `SEKIBAN_WASM_` and
`WASM_RUNTIME_`. Add `KENBAI_WASM_` explicitly only if necessary.

For embedded PostgreSQL views, install `Sekiban.Dcb.WasmRuntime.MaterializedView` 2.2.0.
Wasmtime now supports caller-owned linkers and in-memory modules. Guest environment
inheritance defaults to off. Pass only required values via `GuestEnvironmentVariables`.

## 2.1.1

Update direct runtime references to 2.1.1 and DCB references to 11.1.1.
Templates 2.2.1 affect new projects. Rebuild existing guests and their manifests.
The separately published preview.7 container is unchanged.

[DCB 11.1.1](https://github.com/J-Tech-Japan/Sekiban/releases/tag/dcb-v11.1.1)
does not require an event migration or a full Orleans restart from 11.1.0.
On stores with checkpoint CAS, a failed slot read or mismatched payload can
trigger full replay. Follow the upstream consistency guidance for shared stores.
The faster first-query path applies to Orleans multi-projections with a positive
`FirstQueryCatchUpMaxWaitMs`. This update does not change that setting.

## 2.1.0

Update all four runtime package references you use to 2.1.0 and align direct
Sekiban.Dcb references with 11.1.0. For existing generated solutions, update
the Domain, Runner or AppHost references as applicable and rebuild the Wasm
and manifest. Installing Templates 2.2.0 only affects new projects.

No event rewrite is required. For Orleans, see the upstream
[11.1.0 rolling upgrade notes](https://github.com/J-Tech-Japan/Sekiban/releases/tag/dcb-v11.1.0)
on checkpoint revisions during mixed-version writes. This update adds no
external-value provider bridge to the Wasm ABI. The independently published
preview.7 container is unchanged.

## 2.0.0

Upgrade all Sekiban.Dcb.WasmRuntime packages to 2.0.0 together. Pin the
host's Sekiban.Dcb packages to 11.0.1 and check transitive packages with
`dotnet package list --include-transitive`. Remove 10.x DCB references.
Use the .NET 11 SDK and ASP.NET Core 11 for the HTTP host. Rebuild the host
and its adapters. Drain and restart Orleans silos together to avoid mixing
DCB major versions in a cluster. A net10.0 library consumer still needs DCB 11.

### Projection callers

In 1.0.0, a caller used `types.GetProjectorVersion(name).GetValue()`.
In 2.0.0, handle exceptions at the operation boundary and use direct values.

```csharp
string version = types.GetProjectorVersion(name);
var metadata = await host.GetStateMetadataAsync();
```

Remove ResultBox checks from manifest projector lookup, payload creation,
serialization and projection. An unknown projector throws. State reads,
snapshot operations and queries on WasmProjectionActorHost return Task<T>.
Await the operation inside the try block. Preserve OperationCanceledException.
A missing persisted snapshot is a nullable store result.

ISerializedDcbClient keeps ResultBox responses. InProcSerializedDcbClient
converts tag read and commit errors back to that contract and propagates
cancellation. The serialized HTTP payload and guest ABI are unchanged.
No guest rebuild is required solely for this host upgrade.

The stock template targets .NET 11 with NetWasm.Sdk 0.17.0. Existing
generated projects need manual dependency updates. The Aspire decider
continues to build its NativeAOT WASI guest with SDK 10. The separate
preview.7 image does not contain the new host. Build the HTTP host from
the v2.0.0 source for DCB 11.

## 1.0.0

Install the .NET 11 SDK for the standard build and the ASP.NET Core 11
runtime for the framework-dependent HTTP host. Upgrade all runtime references
to 1.0.0 together. Applications staying on .NET 10 can consume net10.0
libraries. The NativeAOT WASI build still requires SDK 10 or Docker.
Install the new templates explicitly. Rebuild existing payload-only modules
to use NetWasm 0.17.0. The preview.7 container remains separately versioned.

This file is the source of truth for public preview migration guidance.

See [`versioning-and-changelog.md`](versioning-and-changelog.md) for the rules
that decide when a migration note is required.
The current preview public API comparison baseline is
[`../../reports/public-release/public-api-semver-baseline.md`](../../reports/public-release/public-api-semver-baseline.md).

## Unreleased

No breaking public contract change beyond the preview.7 entries below.

## 1.0.0-preview.7

### TypeScript: retired host SDK in favor of public DCB packages

- Affected packages / paths: the unpublished TypeScript host SDK (removed);
  TypeScript samples and smoke now use `@sekiban/dcb-core`, `@sekiban/dcb-domain`,
  and `@sekiban/dcb-client` `0.2.0`.
- Changed public contract: the unpublished host SDK surface is gone; public DCB
  TypeScript packages own command/read transport and domain typing.
- Required consumer action: replace retired host SDK imports with the published
  `@sekiban/dcb-*` `0.2.0` packages and `createSekibanExecutor`. Regenerate or
  hand-migrate executor wiring per the updated npm TS samples and
  `src/wasm-projectors/typescript/README.md`.
- Compatibility evidence: SWR-G089 / PR #296 registry-backed smoke and
  transport/read-claim tests.
- Known fallback: none — the host SDK package was never published to npm.

### Component guests: `apply-event` WIT carries `event-tags`

- Affected packages: component-model WASM guests built against
  `sekiban:wasm/sekiban-projector`; host/runtime packages built from this
  repository at `1.0.0-preview.7`.
- Changed public contract: `apply-event` adds a `list<string> event-tags`
  parameter after `payload-json`. Hosts pass the saved event tag list in
  declaration order; guests must accept and honor it for tag fidelity.
- Required consumer action: rebuild component guests against the updated WIT,
  thread the tag list through `apply-event`, and rerun projector smoke. TypeScript
  guests should follow `src/wasm-projectors/typescript/src/guest.ts` and the
  domain pin at commit `681da42`.
- Compatibility evidence: SWR-G092 / PR #298 `TagProbeProjector` and negative
  controls in `TypeScriptComponentGuestTests`.
- Known fallback: reactor (non-component) guests are unchanged.

## Template For Breaking Changes

Use this shape when a public preview release changes consumer-visible behavior:

```markdown
## 1.0.0-preview.<n>

- Affected packages:
- Changed public contract:
- Required consumer action:
- Compatibility evidence:
- Known fallback:
```
