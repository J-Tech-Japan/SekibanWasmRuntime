# Projection contracts and replacing the Orleans host

Design investigation for [#368](https://github.com/J-Tech-Japan/SekibanWasmRuntime/issues/368#issuecomment-8235783688). Observations cover Runtime 2.4.0 at `2f6aa5a` and Sekiban.Dcb 11.2.1. The proposals below have no compatibility or release status.

See the [executable projection v1 reference profile](projection-v1.md) for the subset now checked on the current adapters.

The question for a replacement host is whether **the same artifact for each role** produces the same visible results from the same history. A shared language, Wasm target, or HTTP API alone cannot answer it. Track three claims separately.

| Claim | Evidence required |
|---|---|
| Domain source reuse | Same domain rules, possibly a different SDK adapter or build |
| Binary reuse (investigation target) | Identical artifact digest, supported imports, initialization, memory ownership, calls, errors and inputs on both hosts |
| Stored state reuse | Compatible snapshot envelope, concurrency metadata or physical database schema. Leave this outside the first experiment if full replay is feasible |

## What runs today

| Role | Input and result | Authority outside the guest |
|---|---|---|
| TagState | Events for one tag and projector → serialized decision state | Tag identity, history selection, version and cursor, consistency with writes |
| In-memory MultiProjection | An ordered feed across tags → queryable live state | Subscription, catch-up, ownership, recovery and read readiness |
| Materialized View (MV) | View identity, table bindings and event → SQL statements, possibly after a scoped read | Schema verification, database isolation, transaction and position |

### Single tag

The upstream [TagStateGrain][tag] reads by tag. The [accumulator][acc] takes a `SerializableTagState` via `ApplyState`. On a projector name or version mismatch, `ResetToInitial` resets progress and tag metadata. It leaves the guest instance and `_cachedState` intact. An immediate `GetSerializedState` can therefore return the rejected envelope when called directly. The grain filters out a mismatched version before resolving the read position and creates a fresh accumulator for replay. The accumulator’s serializable event path sorts by ordinal sortable ID and excludes IDs at or below the cursor or above the optional upper bound. `GetSerializedState` returns a host envelope with tag, progress and projector information. The state version and the registered projector version have different jobs.

A reset alone does not fetch older events. A replacement must restart the read at the appropriate origin after invalidation. Test two tags on one event and concurrent commands against the same tag. Reproducing the projected JSON alone says nothing about conditional append correctness.

### Multiple tags in memory

[MultiProjectionGrain][multi] orchestrates the [actor interface][actor]. Runtime's [WasmProjectionActorHost][host] receives serializable events. During catch-up it can use a batch for multiple events when the instance supports it. Single-event execution also exists. Keep the delivered order and test the actual path. Optional legacy filtering and orphan skipping are host policies gated by environment switches. Record them in fixtures, including the default off case.

`GetStateMetadataAsync` reports the same current cursor for safe and unsafe positions here. This does not establish a durable watermark. The grain also coordinates persistence and external snapshot storage. The host stream envelope carries progress and projector information around the guest state. Do not transfer a guest state string as if it were this entire checkpoint.

There is a recovery asymmetry worth testing. [WasmProjectionRuntime.DeserializeState][runtime] checks a supplied non-null projector version against the registration. The actor's `RestoreSnapshotFromStreamAsync` has no equivalent version comparison inside that method. Higher layers can impose checks. Neither observation proves a complete replay or an end-to-end version bypass. Trace rejection, missing version and full replay separately. The [manifest][manifest] supplies projector version independently of a module hash.

### Materialized View

[EmbeddedMaterializedViews][embedded] exposes initialization, catch-up and apply outside the grain lifecycle. The [executor interface][mv] and [Wasmtime adapter][mvabi] implement the [MV contract][contract]. For `sekiban-wasm-mv/1`, each string below occupies a UTF-8 pointer and length, version is i32, and results are packed i64.

| Call | Meaning |
|---|---|
| `mv_metadata()` | Discover ABI, capabilities, identities and logical tables. Reconcile with the manifest and digest of the effective core bytes before use |
| `mv_initialize(name, version, bindingsJson)` | Return initialization statements for host validation and execution |
| `mv_apply_event(name, version, bindingsJson, eventJson)` | Return statements or signal an error. Preserve event type, JSON payload, sortable ID and tags |
| `env.mv_host_query_rows(sql, paramsJson, rowLimit)` | Synchronous guest-to-host read during apply through the scoped query port. Preserve binding, parameter, row and statement restrictions |

The host owns reads from the resulting view. The callback is for computing the update. Check provider and verified schema support separately from ABI loading. In [MvExecutorBase][db], inspect `LockAndCheckApplyAsync`, the DML path, `UpdatePositionAsync` and commit. The position update uses the transaction containing the writes. Keep lock and expected-position checks on retries. This observation about apply does not guarantee transactional schema changes on all providers.

## Which Wasm can travel?

In the [stock benchmark][stock], Rust, Blood, Go and NetWasm C# share this core subset. Rebuild with the benchmark instructions, compare SHA-256 with [recorded modules][results], then run `wasm-tools validate` and inspect imports, exports and types with `wasm-tools print`. The inspected binaries matched all four digests.

```text
memory
alloc(size) -> ptr
dealloc(ptr, size)
create_instance(projectorTypePtr, len) -> id
apply_event(id, typePtr, typeLen, payloadJsonPtr, payloadLen)
serialize_state(id) -> i64
restore_state(id, statePtr, stateLen)
```

[Core adapter][core] arguments here are i32. Copy UTF-8 bytes into guest memory. Copy the packed result out before releasing it (high 32 bits pointer, low 32 bits byte count). Handle zero and bounds before access. The loader invokes `_initialize` or falls back to `_start` when available. Rust and Blood samples had no imports. Go imports WASI Preview 1 functions including clock and random. C# imports `get-random-u64` from `cm32p2|netwasm:runtime/random@1`. Imports alone do not show that business results depend on randomness.

The simple apply above carries neither tags nor position. Check the selected metadata, sortable, tags, buffered and batch variants and optional `execute_query` / `execute_list_query` exports before claiming parity. The [TypeScript component WIT][wit] has a list of tags but no explicit sortable ID in `apply-event`. It takes a [component adapter][component]. These stock examples cannot certify tag recovery, actor queries or MV. [Serialized DCB HTTP compatibility][http] covers another boundary.

## Proposed seams for a host experiment

Keep Orleans as the reference. First separate responsibilities in the design. Changing the actor library would address only some of them.

1. **Runtime and guest adapter.** Resolve immutable artifact, role, ABI profile, version, permitted imports and budgets before activation. Reject missing required metadata or query support instead of silently dropping inputs. Keep instance lifetime, memory, trap handling and output validation here. Require repeatable output under replay. Reject or control clock, random and external side effects where observable.
2. **DCB event and ownership layer.** Scope by service, projection identity and version, plus tag where applicable. Establish a unique order and stable upper bound, with explicit gap, late-event and duplicate rules. A subscription is a wake-up hint if the store can fill gaps. Serialize writers and reject commits from a former owner using a generation token and expected progress. Preserve conditional tag writes in the authoritative store.
3. **Separate persistence paths.** Publish a memory snapshot reference only after its bytes are durable and the owner still holds the expected position. On traps discard the dirty instance and rebuild from a known checkpoint. For MV keep SQL and progress together under database concurrency control. Never advance past a poison event silently. Define how readers see lag, faults and rebuilds.
4. **Deployment adapters.** Bind these duties to grains today. A single-process Rust harness could next test Wasm execution and recovery with a recorded feed. A distributed replacement would still need ownership transfer, retries, persistence, tenant isolation and subscription tests. Defer framework selection.

The [Runtime project][proj] references Orleans.Core and the [MV project][mvproj] references MaterializedView.Orleans. Embedded execution is a useful seam but does not remove those package dependencies. Before moving types, determine with Sekiban maintainers whether a host-independent DCB contract can own the event, conditional write, progress and query semantics. Runtime can describe guest profiles and adapters locally. Keep scheduling and deployment configuration in each host.

### Non-resident TypeScript hosts

For a Cloudflare deployment explore **MV first**, with memory MultiProjection still available on hosts that can retain or restore it. [Durable Object hibernation](https://developers.cloudflare.com/durable-objects/concepts/durable-object-lifecycle/) discards in-memory state. Explicit persistence matters even when memory is available during a turn. The existing [HTTP host][program] offers `materialized-view-only` with unavailable MultiProjection endpoints (503). This is a useful behavior to test, not proof of Cloudflare support.

Try a guest returning statements without performing reads first. Even an unused declared import needs a compatible binding. Then test a guest that reads prior rows. An async-only database client cannot directly supply the synchronous packed return mid-call. Verify a synchronous transactional bridge or reject this profile before applying. A new two-phase guest protocol would require a separate compatibility decision. Independently verify module loading, imports, resource limits, SQL dialect, binding policy and atomic progress on the target. No edge host was run in this investigation.

## Proposed migration rehearsal

If the full event history, decoder versions, identities and stable ordering are available, try one rebuild in a fresh generation. Otherwise stop and resolve retention or bootstrap requirements. Record the old reader's position, replay to a common bounded cut, compare outputs, catch up the tail, fence previous writers and switch routing only at verified parity. Keep the old generation isolated and able to catch up before routing back. Never reissue commands or external effects during replay. Measure rebuild time, peak memory, lag and cutover pause separately. Decide the allowed write pause and rollback window before production use.

## Proposed conformance cases before a Rust host

Capture reference inputs, artifact digests, configuration, outputs and committed cursors on the current host. Repeat on a cold instance and compare observable results at identical positions. Compare semantic JSON and ordered query rows where order is defined. Preserve numeric precision. Do not require equal snapshot bytes.

| Fixture | Required observation to evaluate |
|---|---|
| One tag, receive 10 then ship 4, restore between events, bounded read, second tag | 10 at the first cut, 6 at the second, unaffected unrelated tag. Stale expected version cannot append |
| Interleaved tags, single vs batch catch-up, live handoff, duplicate boundary | Same query and list results and progress as ordered replay, no double count |
| Replace version, missing version, corrupt snapshot, trap after partial batch | No partial state published. Explicit recovery or failure, then parity after clean replay |
| Kill owner during persistence, reactivate, late prior-owner commit | New owner recovers committed progress. Stale commit rejected, service scopes isolated |
| MV with and without callback, crash between SQL and position, retry | Same rows and position after restart, no partial commit. Reject unbound table, unsupported schema or capability |
| Drop all host memory, resume from storage, lagging reader | MV remains recoverable, memory queries explicitly unavailable until ready |

These are proposed acceptance tests. The current host may expose gaps. Before writing implementation issues, agree on the minimum binary profiles per role, the authoritative ordering and late-event policy, consistency during catch-up, replay feasibility, database guarantees and which layer owns version rejection. Then run the fixtures on Orleans, followed by the minimal host.

[tag]: https://github.com/J-Tech-Japan/Sekiban/blob/49c69ee08330269ccce97aff4796e27dcc6f1ac4/dcb/src/Sekiban.Dcb.Orleans.Core/Grains/TagStateGrain.cs
[multi]: https://github.com/J-Tech-Japan/Sekiban/blob/49c69ee08330269ccce97aff4796e27dcc6f1ac4/dcb/src/Sekiban.Dcb.Orleans.Core/Grains/MultiProjectionGrain.cs
[actor]: https://github.com/J-Tech-Japan/Sekiban/blob/49c69ee08330269ccce97aff4796e27dcc6f1ac4/dcb/src/Sekiban.Dcb.Orleans.Core/Runtimes/IProjectionActorHost.cs
[db]: https://github.com/J-Tech-Japan/Sekiban/blob/49c69ee08330269ccce97aff4796e27dcc6f1ac4/dcb/src/Sekiban.Dcb.MaterializedView/MvExecutorBase.cs
[acc]: ../../src/lib/Sekiban.Dcb.WasmRuntime/WasmTagStateProjectionPrimitive.cs
[host]: ../../src/lib/Sekiban.Dcb.WasmRuntime/WasmProjectionActorHost.cs
[runtime]: ../../src/lib/Sekiban.Dcb.WasmRuntime/WasmProjectionRuntime.cs
[manifest]: ../../src/runtime/Sekiban.Dcb.WasmRuntime.Host/SekibanRuntimeManifest.cs
[embedded]: ../../src/lib/Sekiban.Dcb.WasmRuntime.MaterializedView/EmbeddedMaterializedViews.cs
[mv]: ../../src/lib/Sekiban.Dcb.WasmRuntime.MaterializedView/IWasmMaterializedViewExecutor.cs
[mvabi]: ../../src/lib/Sekiban.Dcb.WasmRuntime.MaterializedView/WasmtimeMaterializedViewExecutor.cs
[contract]: wasm-materialized-view-contract.md
[stock]: ../../benchmarks/stock/README.md
[results]: ../../benchmarks/stock/results-2026-12-29.json
[core]: ../../src/lib/Sekiban.Dcb.WasmRuntime.Wasmtime/WasmtimePrimitiveProjectionInstance.cs
[component]: ../../src/lib/Sekiban.Dcb.WasmRuntime.Wasmtime/WasmtimeComponentProjectionInstance.cs
[wit]: ../../src/wasm-projectors/typescript/wasm/sekiban-wasm.wit
[http]: serialized-dcb-v1.md
[proj]: ../../src/lib/Sekiban.Dcb.WasmRuntime/Sekiban.Dcb.WasmRuntime.csproj
[mvproj]: ../../src/lib/Sekiban.Dcb.WasmRuntime.MaterializedView/Sekiban.Dcb.WasmRuntime.MaterializedView.csproj
[program]: ../../src/runtime/Sekiban.Dcb.WasmRuntime.Host/Program.cs
