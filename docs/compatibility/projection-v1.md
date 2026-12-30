# Projection reference profile v1

This is a test contract for Runtime 2.4.0 at `878c8c0` and Sekiban.Dcb 11.2.1. The reference is the Wasmtime execution path used by the Orleans host. The tests invoke its adapters directly, without a running silo. This profile defines comparison points for [#368](https://github.com/J-Tech-Japan/SekibanWasmRuntime/issues/368). It changes no public interface and makes no compatibility promise for future releases.

**Pass rule.** For the inputs and operation sequences in the [portable suite](../../conformance/projection-v1/README.md), compare the visible values and positions below. Report any unsupported role separately. A passing role does not imply the others pass. The reference observation about duplicate delivery is diagnostic only.

## Common inputs and scope

Each event has a type, JSON payload, tag, unique event ID and sortable position. Preserve positions as strings, including leading zeroes. This fixture uses 30 ASCII digits (19 ticks and 11 suffix digits), ordinal order, one service, one tag per event and no ties. Event IDs identify events independently of the order key. Positions are never floating-point numbers. The guest handles arithmetic. The host selects the feed and owns progress.

Use the identical guest artifact for a binary comparison. Compile the supplied WAT once and distribute those bytes if comparing engines. The [guest interface inventory](projection-host-portability.md#which-wasm-can-travel) describes memory ownership, packed results and richer profiles. Here the core guest exports memory, alloc, dealloc, create_instance, apply_event, serialize_state, restore_state and execute_query. Its basic apply sees the type and payload only. It has no imports, batch export or component interface. It also exports the separate [MV ABI](wasm-materialized-view-contract.md). Sharing one test module imposes no requirement to combine roles in application modules.

## Required comparisons

### TagState

The caller scopes history to one tag and projector. The serializable accumulator orders that input and admits events after the restored cursor through the inclusive upper bound. Compare payload, tag group and content, event count (state version), last position and projector identity. The projector version is independent of the event count. A compatible restart with overlapping history must preserve state and apply only the tail.

For a changed projector version, use a **fresh** accumulator, check its initial progress and replay from origin with both matching events supplied in reverse order. Verify the cursor ends at the greater position. The caller supplies the history. The [grain filters cached versions](projection-host-portability.md#single-tag) before replay. Direct reset can retain a cached envelope. The test checks state after full replay and does not rely on reading an invalidated envelope. Tag selection and conditional append remain caller responsibilities outside the tested accumulator.

### In-memory MultiProjection

Pass the ordered multi-tag prefix in one catch-up call and compare the total query, current version, last event ID and position. Save the host snapshot, destroy the instance and engine, restore in a fresh host and query before adding the live tail. Compare the final result with a separate replay delivered one event at a time. Reject malformed snapshot JSON without changing these observable results.

This checks the [actor host](projection-host-portability.md#multiple-tags-in-memory), including fallback for a guest without a batch export. Host snapshot bytes, compression and the current equality of safe and unsafe cursors are outside the comparison. There is no claim of durable publication, stream ownership, late-event handling or cross-host snapshot interchange.

### Materialized View

Validate the effective module digest and metadata against the registration. Bind service, view name, integer view version and logical table. Initialize the table and pass event type, payload JSON, position and tags via the MV event envelope. The guest returns SQL and the host owns execution and checkpoint updates. Compare committed row count, sum, applied version and registry position. A failed progress update must leave both rows and progress at the preceding cut. Retry the rolled-back event on a fresh executor and verify the final cut.

The fixture uses SQLite, a file-backed database, the default table mapping and development mode `CreateOrEnsure`. It exercises direct stream apply. The guest reads the delta from compact event JSON, uses fixed SQL and never calls `mv_host_query_rows`. Passing does not establish provider portability, verified schema support, callback behavior or edge deployment readiness.

## Observations and unresolved guarantees

**Stream redelivery can repeat DML.** On the pinned [executor](https://github.com/J-Tech-Japan/Sekiban/blob/49c69ee08330269ccce97aff4796e27dcc6f1ac4/dcb/src/Sekiban.Dcb.MaterializedView/MvExecutorBase.cs#L1417-L1426), equal positions within one call are grouped. Stream input in another call can pass the current position filter. The test's unconditional INSERT produced four rows and a total of 4 after redelivering the final −2. The position stayed at event 3 while the applied version became 4. Atomic rollback does not make a previously successful operation idempotent. This is a direct adapter observation, not evidence that Orleans actually redelivers this sequence. Do not require other hosts to repeat the write. Decide where deduplication belongs before promising exactly-once effects.

The [design investigation](projection-host-portability.md#proposed-conformance-cases-before-a-rust-host) lists remaining cases. Distributed fencing, tag write races, retention, version migration, readiness during rebuild, tenant isolation, component guests, list queries, real batch exports and callback-dependent views require separate evidence. No actor framework selection or upstream type move follows from this profile.
