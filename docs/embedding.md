# Embedding Wasmtime

Call `WasmtimeRuntime.DefineSekibanImports(linker)` once on a fresh linker.
The snapshot namespace below is WASI Preview 1 from Wasmtime 51.0.2 plus
two adapter stubs. Append both `@0.2.0` and `@0.2.6` to every
`wasi:` module below. These are core module shims with limited functionality.
Validate function types as well as names. The additional `env.mv_host_query_rows`
(five i32 parameters, i64 result) is separate. Primitive projections use a
zero-returning stub and the MV executor provides the scoped implementation.

## Import names

- `cm32p2|netwasm:runtime/random@1` — `get-random-u64` takes no arguments
  and returns one i64 with fresh random bits for NetWasm 0.18 hash seeds.
  Upgrade the host first and remove any duplicate registration in custom linkers.

- `wasi_snapshot_preview1` — `adapter_close_badfd`, `adapter_open_badfd`, `args_get`, `args_sizes_get`, `clock_res_get`, `clock_time_get`, `environ_get`, `environ_sizes_get`, `fd_advise`, `fd_allocate`, `fd_close`, `fd_datasync`, `fd_fdstat_get`, `fd_fdstat_set_flags`, `fd_fdstat_set_rights`, `fd_filestat_get`, `fd_filestat_set_size`, `fd_filestat_set_times`, `fd_pread`, `fd_prestat_dir_name`, `fd_prestat_get`, `fd_pwrite`, `fd_read`, `fd_readdir`, `fd_renumber`, `fd_seek`, `fd_sync`, `fd_tell`, `fd_write`, `path_create_directory`, `path_filestat_get`, `path_filestat_set_times`, `path_link`, `path_open`, `path_readlink`, `path_remove_directory`, `path_rename`, `path_symlink`, `path_unlink_file`, `poll_oneoff`, `proc_exit`, `proc_raise`, `random_get`, `sched_yield`, `sock_accept`, `sock_recv`, `sock_send`, `sock_shutdown`
- `wasi:io/error` — `[resource-drop]error`
- `wasi:io/poll` — `[method]pollable.block`, `[resource-drop]pollable`, `poll`
- `wasi:io/streams` — `[method]input-stream.blocking-read`, `[method]input-stream.subscribe`, `[method]output-stream.blocking-flush`, `[method]output-stream.check-write`, `[method]output-stream.subscribe`, `[method]output-stream.write`, `[resource-drop]input-stream`, `[resource-drop]output-stream`
- `wasi:cli/terminal-input` — `[resource-drop]terminal-input`
- `wasi:cli/terminal-output` — `[resource-drop]terminal-output`
- `wasi:filesystem/types` — `[method]descriptor.advise`, `[method]descriptor.append-via-stream`, `[method]descriptor.get-flags`, `[method]descriptor.metadata-hash`, `[method]descriptor.metadata-hash-at`, `[method]descriptor.open-at`, `[method]descriptor.read`, `[method]descriptor.read-directory`, `[method]descriptor.read-via-stream`, `[method]descriptor.readlink-at`, `[method]descriptor.set-size`, `[method]descriptor.stat`, `[method]descriptor.stat-at`, `[method]descriptor.unlink-file-at`, `[method]descriptor.write-via-stream`, `[method]directory-entry-stream.read-directory-entry`, `[resource-drop]descriptor`, `[resource-drop]directory-entry-stream`
- `wasi:sockets/udp` — `[resource-drop]incoming-datagram-stream`, `[resource-drop]outgoing-datagram-stream`, `[resource-drop]udp-socket`
- `wasi:sockets/tcp` — `[method]tcp-socket.finish-connect`, `[resource-drop]tcp-socket`
- `wasi:cli/terminal-stdin` — `get-terminal-stdin`
- `wasi:cli/terminal-stdout` — `get-terminal-stdout`
- `wasi:cli/terminal-stderr` — `get-terminal-stderr`
- `wasi:cli/environment` — `get-environment`
- `wasi:cli/exit` — `exit`
- `wasi:cli/stdin` — `get-stdin`
- `wasi:cli/stdout` — `get-stdout`
- `wasi:cli/stderr` — `get-stderr`
- `wasi:clocks/monotonic-clock` — `now`, `subscribe-duration`, `subscribe-instant`
- `wasi:clocks/wall-clock` — `now`
- `wasi:filesystem/preopens` — `get-directories`
- `wasi:random/random` — `get-random-bytes`

## Caller-owned execution

Use a dedicated store for each service. Arm limits before instantiation, including
start functions. For example, for a core module importing only the names above:

```csharp
using var engine = new Engine(new Config().WithGc(true).WithEpochInterruption(true));
using var store = new Store(engine);
store.SetLimits(512L * 1024 * 1024);
store.SetWasiConfiguration(new WasiConfiguration());
using var linker = new Linker(engine);
WasmtimeRuntime.DefineSekibanImports(linker);
using var module = Module.FromBytes(engine, identity, coreBytes);
using var clock = new Timer(_ => engine.IncrementEpoch(), null, 10, 10);
store.SetEpochDeadline(100);
var instance = linker.Instantiate(store, module);
store.SetEpochDeadline(100);
instance.GetAction("_initialize")?.Invoke();
```

Reset the relative deadline before each operation. Keep the clock running
independently and drain timer callbacks before disposing the engine. Epochs
interrupt guest execution. Set separate database timeouts and upload, compile
and process memory budgets. Discard failed instances and their stores.

For ordinary projections use `WasmtimeModuleCache.GetOrLoad(identity, bytes)`
and pass a projector-name-to-module dictionary to the four-argument
`WasmtimePrimitiveProjectionHost`. Keep the cache and engine alive. Use immutable
content identities and bound cache lifetime. Identity checks cover the complete
upload. `ComputeEffectiveModuleSha256` covers the executable core (largest
embedded core, last on ties). Verify the expected digest from trusted metadata.
This extraction path does not implement arbitrary component worlds. Use
the caller-owned linker above and `WasmtimePrimitiveProjectionInstance` for
custom budgets. The pooled host does not automatically set deadlines.

## PostgreSQL materialized views

Install `Sekiban.Dcb.WasmRuntime.MaterializedView` and use the existing
`Sekiban.Dcb.WasmRuntime.Host.MaterializedView` namespace. For each service:

1. Use a separate database and role with a trusted search path and no access
   to other services. Supply that service's event store factory. Validate
   trusted view declarations and the SHA-256 of core bytes via
   `WasmMaterializedViewContractValidator.ValidateBytes(identity, coreBytes, declarations, engine, validationStore)`.
   Apply limits and a deadline to this separate validation store.
2. Create a fresh limited store on the same engine. Supply the validation result,
   engine, store, `s => s.SetEpochDeadline(100)` and logger to
   `WasmtimeMaterializedViewExecutor`. Dispose the executor before the store.
3. Construct `EmbeddedMaterializedViews(serviceId, connectionString, eventStoreFactory, executor, loggerFactory, mode)`.
   Call `InitializeAsync(view, version)`, then `ApplyAsync` or `CatchUpOnceAsync`.
   Use CreateOrEnsure for a schema-less guest. The default VerifyAndExecute
   requires schema metadata.

Embedding enforces `ServiceBoundSqlPolicy`. Initialization accepts CREATE TABLE
IF NOT EXISTS on bound names. Apply accepts parameterized INSERT with optional
ON CONFLICT, filtered UPDATE and DELETE. Queries require a bounded SELECT on
a bound table. An explicit LIMIT must end the query with one positive decimal
literal (an optional final semicolon is accepted). Unsupported syntax fails closed. This subset complements role
isolation. Existing standalone HTTP registrations retain their own policy.
