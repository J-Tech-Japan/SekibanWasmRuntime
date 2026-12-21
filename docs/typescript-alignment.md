# TypeScript decision and transport boundary (#283)

Decisions stay in the caller. Use the published `@sekiban/dcb-domain` and
executor facade for schema validation, declared reads, conflict retry and
coherent decisions. [#296](https://github.com/J-Tech-Japan/SekibanWasmRuntime/pull/296)
retired the separate `@sekiban/ts` client and its finalizeCommand implementation.

Runtime Host supplies the HTTP transport for serialized DCB V1.
The [portable suite and golden weather profile](../conformance/serialized-dcb-v1/)
exercise the five endpoints without importing an SDK. See the
[conformance evidence](../reports/compatibility/serialized-dcb-v1-conformance.md),
[#290](https://github.com/J-Tech-Japan/SekibanWasmRuntime/pull/290) for repeatable
headers, [#298](https://github.com/J-Tech-Japan/SekibanWasmRuntime/pull/298) for
saved event tags and [#301](https://github.com/J-Tech-Japan/SekibanWasmRuntime/pull/301)
for client error codes.

Keep the projector WIT boundary focused on projections and queries.
Decide-over-WASM remains an open Phase 2 design question. Cross-transport
equivalence, the upstream C# mapping and Durable Object scope require their
respective owners' evidence. The HTTP suite alone cannot establish those claims.
