# Projection v1 portable vectors

[Reference contract](../../docs/compatibility/projection-v1.md) · [stock.json](stock.json) · [test guest](stock.wat) · [reference runner](../../src/internalUsages/cs/SekibanWasm.Cs.Tests/ProjectionConformanceTests.cs)

Run from a checkout with the pinned submodules initialized, .NET 11 and native Wasmtime support. The test project compiles the text guest in memory. No database service or language SDK for the guest is needed.

```sh
dotnet test src/internalUsages/cs/SekibanWasm.Cs.Tests -c Release --filter FullyQualifiedName~ProjectionConformanceTests
```

For an independent runner, compile once with `wasm-tools parse conformance/projection-v1/stock.wat -o stock.wasm` and pass the same bytes to each engine. Keep each role in a separate instance. This fixture is deliberately limited to this short history. It uses a one-page bump allocator, fixed output buffers with no-op deallocation, signed single-digit inputs and nonnegative single-digit totals. Its SQL targets the default SQLite table and expects compact `"payloadJson":"-2"` style encoding. It is unsuitable for untrusted inputs or load tests.

## Procedure

Use `profile = projection-v1`. Event and cut indices below are one-based. Encode payloads as UTF-8 decimal JSON. Supply the event tag as a one-element list. Use the supplied ID and position unchanged. `checkpoint` and `final` specify the number of events and expected total. A cut's cursor is the position of its last event.

| Case | Operations and comparisons |
|---|---|
| Tag restart | For each entry in `tags`, select matching events, reverse them and give the accumulator the checkpoint upper bound. Compare `before`. Restore the envelope into a fresh accumulator for projector stock version 1. Supply the same overlapping history with no upper bound. Compare `after`, `version`, tag identity and the position at `lastEvent` |
| Tag version | For the first tag load its version 1 prefix into a fresh version 2 accumulator. Expect zero progress, then replay that tag's full history in reverse input order and compare its final value, version and last position |
| Memory | Send the prefix together as catch-up, query Total with an empty object, snapshot and restore cold. Check both sides of the restart. Apply the tail live and compare with a fresh one-at-a-time replay. At each cut compare total, count, cursor and last event ID. Attempt to load malformed JSON (a lone opening brace) and require rejection with unchanged results |
| MV | Use service conformance, view stock version 1 and logical table changes. Create a fresh executor for each call, retaining only the SQLite file. Apply the prefix. Fail the next position update after the INSERT and verify the prefix again. Remove the failure and retry the tail. At each successful cut check the row count and applied version against count, the sum against total and the position against the cut |
| Reference observation only | In a new database apply the full history plus the final event repeated in the same call. Check the final cut. Resend that event in a second call. Compare the return count with `streamRedelivery.applied`, both row count and applied version with `rows`, sum with `total` and cursor with the last position. A change here warrants review of the observation, never a requirement to introduce duplicate effects |

Exclude the observation when evaluating a new host. The .NET runner marks it with `Category=ReferenceObservation`. The existing CI test job runs all five cases.
