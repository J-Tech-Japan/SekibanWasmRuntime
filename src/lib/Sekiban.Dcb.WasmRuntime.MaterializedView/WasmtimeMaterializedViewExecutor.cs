using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Sekiban.Dcb.MaterializedView;
using Sekiban.Dcb.WasmRuntime.Wasmtime;
using global::Wasmtime;

namespace Sekiban.Dcb.WasmRuntime.Host.MaterializedView;

/// <summary>
///     Wasmtime-backed executor for the MV exports (<c>mv_metadata</c>, <c>mv_initialize</c>,
///     <c>mv_apply_event</c>). Maintains a dedicated Wasmtime instance for MV calls and wires
///     the <c>mv_host_query_rows</c> host import so the WASM module can read the projected
///     Postgres tables mid-apply (sync — see class docs for the rationale).
///
///     <para>
///     Instance scope: single shared <see cref="Store"/> + <see cref="Instance"/> for all MV
///     views. MV projectors are effectively stateless (all state is in Postgres), and the MV
///     dispatch inside the WASM module is view-keyed so one instance can serve every registered
///     materialized view. Keeps this pool separate from <c>WasmtimePrimitiveProjectionHost</c>
///     so MV calls do not contend with MultiProjection catch-up.
///     </para>
///
///     <para>
///     Concurrency: a <see cref="SemaphoreSlim"/> serializes access to the Wasmtime instance
///     (Wasmtime <c>Store</c> is not thread-safe). This is fine because
///     <c>MaterializedViewGrain</c> already serializes catch-up/stream-apply per view.
///     </para>
/// </summary>
public sealed class WasmtimeMaterializedViewExecutor : IWasmMaterializedViewExecutor, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    // Capture the Sekiban `IMvApplyQueryPort` for the ongoing mv_apply_event call so the host
    // import can route `mv_host_query_rows` callbacks back through it. AsyncLocal works because
    // Wasmtime host callbacks run synchronously on the same thread that invokes the WASM export.
    private readonly AsyncLocal<IMvApplyQueryPort?> CurrentQueryPort = new();

    private readonly WasmMaterializedViewRuntimeOptions _options;
    private readonly ILogger<WasmtimeMaterializedViewExecutor> _logger;
    private readonly Engine _engine;
    private readonly Action<Store>? _beforeCall;
    private readonly bool _borrowedStore;
    private bool _failedInitialization;
    private readonly SemaphoreSlim _instanceGate = new(1, 1);

    private Module? _module;
    private Store? _store;
    private Instance? _instance;
    private Memory? _memory;
    private Func<int, int>? _alloc;
    private Action<int, int>? _dealloc;
    private Func<long>? _mvMetadata;
    // Signatures: view name (ptr+len) + viewVersion + bindings json (ptr+len) [+ event json (ptr+len) for apply]
    private Func<int, int, int, int, int, long>? _mvInitialize;
    private Func<int, int, int, int, int, int, int, long>? _mvApplyEvent;

    public WasmtimeMaterializedViewExecutor(
        WasmMaterializedViewRuntimeOptions options,
        WasmtimeRuntime runtime,
        WasmtimeModuleCache moduleCache,
        ILogger<WasmtimeMaterializedViewExecutor> logger)
    {
        _options = options;
        _engine = runtime.Engine;
        _logger = logger;
    }

    /// <summary>The host retains ownership of both engine and store. Supply a fresh,
    /// service-exclusive store. The callback arms one budget covering all guest work
    /// for each operation, including first instantiation, allocation and cleanup.</summary>
    public WasmtimeMaterializedViewExecutor(
        WasmMaterializedViewValidationResult validatedModule,
        Engine engine, Store store, Action<Store> beforeCall,
        ILogger<WasmtimeMaterializedViewExecutor> logger)
    {
        ArgumentNullException.ThrowIfNull(validatedModule);
        if (!validatedModule.InstantiatedModuleSha256.Equals(validatedModule.ModuleSha256, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Module bytes differ from the declared digest.", nameof(validatedModule));
        _options = new() { ModulePath = validatedModule.ModulePath, ValidatedModule = validatedModule };
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _beforeCall = beforeCall ?? throw new ArgumentNullException(nameof(beforeCall));
        _borrowedStore = true;
        _logger = logger;
    }

    private int _bound;
    internal WasmMvApplyHostRegistration[] BindService()
    {
        if (Interlocked.Exchange(ref _bound, 1) != 0)
            throw new InvalidOperationException("Each service requires its own MV executor.");
        return Registrations();
    }

    internal WasmMvApplyHostRegistration[] Registrations() =>
        (_options.ValidatedModule ?? throw new InvalidOperationException("Missing validation result."))
        .Metadata.Select(m => new WasmMvApplyHostRegistration(
            m.ViewName, m.ViewVersion, m.LogicalTables.ToArray(), m)).ToArray();

    public async Task<IReadOnlyList<WasmMvMetadataDto>> GetMetadataAsync(CancellationToken cancellationToken = default)
    {
        await _instanceGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureInstance();
            long packed = _mvMetadata!.Invoke();
            var json = ReadPackedString(packed);
            var metadata = JsonSerializer.Deserialize<List<WasmMvMetadataDto>>(json, JsonOptions) ?? [];
            return metadata;
        }
        finally
        {
            _instanceGate.Release();
        }
    }

    public async Task<IReadOnlyList<WasmMvSqlStatementDto>> InitializeAsync(
        string viewName,
        int viewVersion,
        WasmMvTableBindingsDto tableBindings,
        CancellationToken cancellationToken = default)
    {
        await _instanceGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureInstance();
            var bindingsJson = JsonSerializer.Serialize(tableBindings, JsonOptions);
            var (vnPtr, vnLen) = WriteString(viewName);
            var (bPtr, bLen) = WriteString(bindingsJson);
            try
            {
                long packed = _mvInitialize!.Invoke(vnPtr, vnLen, viewVersion, bPtr, bLen);
                var json = ReadPackedString(packed);
                ThrowIfErrorEnvelope(json, nameof(InitializeAsync), viewName, viewVersion);
                var batch = JsonSerializer.Deserialize<WasmMvStatementBatchDto>(json, JsonOptions) ?? new();
                return batch.Statements;
            }
            finally
            {
                Free(vnPtr, vnLen);
                Free(bPtr, bLen);
            }
        }
        finally
        {
            _instanceGate.Release();
        }
    }

    public async Task<IReadOnlyList<WasmMvSqlStatementDto>> ApplyEventAsync(
        string viewName,
        int viewVersion,
        WasmMvTableBindingsDto tableBindings,
        WasmMvSerializableEventDto serializableEvent,
        IMvApplyQueryPort queryPort,
        CancellationToken cancellationToken = default)
    {
        await _instanceGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var previous = CurrentQueryPort.Value;
        CurrentQueryPort.Value = queryPort;
        try
        {
            EnsureInstance();
            var bindingsJson = JsonSerializer.Serialize(tableBindings, JsonOptions);
            var eventJson = JsonSerializer.Serialize(serializableEvent, JsonOptions);
            var (vnPtr, vnLen) = WriteString(viewName);
            var (bPtr, bLen) = WriteString(bindingsJson);
            var (ePtr, eLen) = WriteString(eventJson);
            try
            {
                long packed = _mvApplyEvent!.Invoke(vnPtr, vnLen, viewVersion, bPtr, bLen, ePtr, eLen);
                var json = ReadPackedString(packed);
                ThrowIfErrorEnvelope(json, nameof(ApplyEventAsync), viewName, viewVersion);
                var batch = JsonSerializer.Deserialize<WasmMvStatementBatchDto>(json, JsonOptions) ?? new();
                return batch.Statements;
            }
            finally
            {
                Free(vnPtr, vnLen);
                Free(bPtr, bLen);
                Free(ePtr, eLen);
            }
        }
        finally
        {
            CurrentQueryPort.Value = previous;
            _instanceGate.Release();
        }
    }

    // ------------------------------------------------------------------------
    // Wasmtime instance lifecycle
    // ------------------------------------------------------------------------

    private void EnsureInstance()
    {
        if (_failedInitialization)
            throw new InvalidOperationException("Recreate the MV executor and store after failed initialization.");
        _beforeCall?.Invoke(_store!);
        if (_instance is not null) return;
        _failedInitialization = true;

        var validatedModule = _options.ValidatedModule
            ?? throw new InvalidOperationException(
                "Materialized-view runtime was activated without a validated WASM module. " +
                "Run WasmMaterializedViewContractValidator before DI activation.");

        if (string.IsNullOrWhiteSpace(validatedModule.ModulePath))
        {
            throw new InvalidOperationException(
                "Materialized-view runtime has no validated module path.");
        }

        // Do not call Module.FromFile or the path cache here. The startup validator read and
        // hashed these exact bytes; instantiation must consume the same immutable snapshot so a
        // path swap/TOCTOU cannot validate module A and execute module B.
        _module = Module.FromBytes(
            _engine,
            Path.GetFileNameWithoutExtension(validatedModule.ModulePath),
            validatedModule.ModuleBytes);
        _store ??= new Store(_engine);
        _store.SetWasiConfiguration(new WasiConfiguration());

        using var linker = new Linker(_engine);
        WasmtimeRuntime.DefineSekibanImports(linker);

        // Host import: mv_host_query_rows(sqlPtr, sqlLen, paramsPtr, paramsLen, rowLimit) -> long
        // WASM receives a packed (ptr, len) long pointing at a JSON-serialized
        // WasmMvQueryResultDto stored in WASM linear memory. WASM is expected to free the
        // buffer via its own `dealloc` export once consumed.
        linker.Define(
            "env",
            "mv_host_query_rows",
            Function.FromCallback<int, int, int, int, int, long>(
                _store,
                (Caller caller, int sqlPtr, int sqlLen, int paramsPtr, int paramsLen, int rowLimit) =>
                    HandleHostQueryRows(caller, sqlPtr, sqlLen, paramsPtr, paramsLen, rowLimit)));

        _instance = linker.Instantiate(_store, _module);
        _memory = _instance.GetMemory("memory")
            ?? throw new InvalidOperationException("WASM MV module does not export 'memory'.");

        // Run WASI _initialize so static field initializers and JsonSerializerContext generators fire.
        var initialize = _instance.GetAction("_initialize") ?? _instance.GetAction("_start");
        initialize?.Invoke();

        _alloc = _instance.GetFunction<int, int>("alloc")
            ?? throw new InvalidOperationException("WASM MV module does not export 'alloc'.");
        _dealloc = _instance.GetAction<int, int>("dealloc")
            ?? _instance.GetAction<int, int>("free")
            ?? throw new InvalidOperationException("WASM MV module does not export 'dealloc' or 'free'.");

        _mvMetadata = _instance.GetFunction<long>("mv_metadata")
            ?? throw new InvalidOperationException("WASM MV module does not export 'mv_metadata'.");
        _mvInitialize = _instance.GetFunction<int, int, int, int, int, long>("mv_initialize")
            ?? throw new InvalidOperationException("WASM MV module does not export 'mv_initialize'.");
        _mvApplyEvent = _instance.GetFunction<int, int, int, int, int, int, int, long>("mv_apply_event")
            ?? throw new InvalidOperationException("WASM MV module does not export 'mv_apply_event'.");

        _failedInitialization = false;
        _logger.LogInformation(
            "Materialized view Wasmtime instance initialized from validated module {ModulePath} ({ModuleSha256}).",
            validatedModule.ModulePath,
            validatedModule.ModuleSha256);
    }

    // ------------------------------------------------------------------------
    // Host import — mv_host_query_rows
    // ------------------------------------------------------------------------

    private long HandleHostQueryRows(
        Caller caller,
        int sqlPtr, int sqlLen,
        int paramsPtr, int paramsLen,
        int rowLimit)
    {
        try
        {
            var callbackContext = WasmMvQueryCallbackScope.Current
                ?? throw new WasmMvQueryPolicyException(
                    "mv_host_query_rows was invoked outside of an active view callback context.",
                    "query-context");

            var callerMemory = caller.GetMemory("memory")
                ?? throw new InvalidOperationException("WASM caller has no 'memory' export.");

            var sql = ReadMemoryString(callerMemory, sqlPtr, sqlLen);
            var paramsJson = ReadMemoryString(callerMemory, paramsPtr, paramsLen);

            // Wire-compat: our WASM module serializes WasmMvParam; Sekiban's IMvApplyQueryPort
            // wants MvParam. The two records are byte-for-byte identical (Name/Kind/ValueJson)
            // so we deserialize via WasmMvParam and then translate — keeping the WASM-side wire
            // DTO stable even as Sekiban's internal types evolve.
            var mvParams = string.IsNullOrWhiteSpace(paramsJson)
                ? new List<WasmMvParam>()
                : JsonSerializer.Deserialize<List<WasmMvParam>>(paramsJson, JsonOptions) ?? new();
            var sekibanParams = mvParams
                .Select(p => new MvParam(p.Name, (MvParamKind)(int)p.Kind, p.ValueJson))
                .ToList();

            var queryPort = CurrentQueryPort.Value
                ?? throw new WasmMvQueryPolicyException(
                    "mv_host_query_rows was invoked outside of an active apply query port.",
                    "query-context");

            WasmMvSqlStatementPolicy.ValidateQuery(callbackContext, sql, sekibanParams, rowLimit);
            var boundedSql = WasmMvSqlStatementPolicy.EnsureBoundedQuery(sql, rowLimit);
            var resultJson = ExecuteQueryToJson(queryPort, boundedSql, sekibanParams, rowLimit);
            var bytes = Encoding.UTF8.GetBytes(resultJson);
            if (bytes.Length == 0)
            {
                return 0;
            }

            var allocFn = caller.GetFunction("alloc")?.WrapFunc<int, int>()
                ?? throw new InvalidOperationException("WASM caller has no 'alloc' export.");
            var ptr = allocFn(bytes.Length);
            if (ptr == 0) return 0;

            bytes.AsSpan().CopyTo(callerMemory.GetSpan(ptr, bytes.Length));
            return ((long)(uint)ptr << 32) | (uint)bytes.Length;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "mv_host_query_rows host import failed.");
            // Surface errors by writing a JSON envelope back to WASM. WASM's HostBackedMvQueryPort
            // detects `{"error":...}` via ThrowIfHostError and rethrows, which the MV grain logs
            // and retries.
            return EncodeErrorForCaller(caller, ex.Message);
        }
    }

    // Async → sync: Wasmtime host imports are synchronous. We block here because the
    // MaterializedViewGrain already serializes apply operations per view. Long-running queries
    // stall the grain; projectors should be written with that in mind.
    //
    // Sekiban's IMvApplyQueryPort returns each row as a JsonElement object (`{col: value, ...}`).
    // WASM's wire contract expects `{rows: MvQueryRowDto[]}` where each row holds
    // `{columns: {col: "<raw json>"}}`. Translate here so both sides agree and the WASM
    // MvQueryRowReader helpers keep working.
    private static string ExecuteQueryToJson(
        IMvApplyQueryPort queryPort,
        string sql,
        IReadOnlyList<MvParam> parameters,
        int rowLimit)
    {
        if (rowLimit == 1)
        {
            var row = queryPort.QuerySingleOrDefaultAsync(sql, parameters, CancellationToken.None)
                .GetAwaiter().GetResult();
            return row is null
                ? "{\"rows\":[]}"
                : "{\"rows\":[" + RowToWasmJson(row.Value) + "]}";
        }

        var rows = queryPort.QueryRowsAsync(sql, parameters, CancellationToken.None)
            .GetAwaiter().GetResult();
        var sb = new StringBuilder("{\"rows\":[");
        for (int i = 0; i < rows.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(RowToWasmJson(rows[i]));
        }
        sb.Append("]}");
        return sb.ToString();
    }

    private static string RowToWasmJson(JsonElement row)
    {
        if (row.ValueKind != JsonValueKind.Object)
        {
            return "{\"columns\":{}}";
        }

        var sb = new StringBuilder("{\"columns\":{");
        var first = true;
        foreach (var prop in row.EnumerateObject())
        {
            if (!first) sb.Append(',');
            first = false;
            sb.Append(JsonSerializer.Serialize(prop.Name));
            sb.Append(':');
            if (prop.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            {
                sb.Append("null");
            }
            else if (prop.Value.ValueKind == JsonValueKind.String)
            {
                // Keep as JSON string so WasmMvQueryRowDto.Columns[name] can round-trip.
                sb.Append(JsonSerializer.Serialize(prop.Value.GetString()));
            }
            else
            {
                // Non-string scalars (numbers, bool, object) get stringified so every column
                // value is string-or-null at the wire level, matching MvQueryRowDto.Columns.
                sb.Append(JsonSerializer.Serialize(prop.Value.GetRawText()));
            }
        }
        sb.Append("}}");
        return sb.ToString();
    }

    private static long EncodeErrorForCaller(Caller caller, string message)
    {
        try
        {
            var callerMemory = caller.GetMemory("memory");
            var allocFn = caller.GetFunction("alloc")?.WrapFunc<int, int>();
            if (callerMemory is null || allocFn is null) return 0;

            var payload = "{\"error\":" + JsonSerializer.Serialize(message, JsonOptions) + "}";
            var bytes = Encoding.UTF8.GetBytes(payload);
            var ptr = allocFn(bytes.Length);
            if (ptr == 0) return 0;
            bytes.AsSpan().CopyTo(callerMemory.GetSpan(ptr, bytes.Length));
            return ((long)(uint)ptr << 32) | (uint)bytes.Length;
        }
        catch
        {
            return 0;
        }
    }

    // ------------------------------------------------------------------------
    // Memory helpers
    // ------------------------------------------------------------------------

    private (int ptr, int len) WriteString(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
        if (bytes.Length == 0) return (0, 0);
        var ptr = _alloc!.Invoke(bytes.Length);
        if (ptr == 0) return (0, 0);
        bytes.AsSpan().CopyTo(_memory!.GetSpan(ptr, bytes.Length));
        return (ptr, bytes.Length);
    }

    private string ReadPackedString(long packed)
    {
        if (packed == 0) return string.Empty;
        var ptr = unchecked((int)(packed >> 32));
        var len = unchecked((int)(packed & 0xFFFFFFFF));
        if (ptr == 0 || len == 0) return string.Empty;
        var result = Encoding.UTF8.GetString(_memory!.GetSpan(ptr, len));
        Free(ptr, len);
        return result;
    }

    private static string ReadMemoryString(Memory memory, int ptr, int len)
    {
        if (ptr == 0 || len <= 0) return string.Empty;
        return Encoding.UTF8.GetString(memory.GetSpan(ptr, len));
    }

    private void Free(int ptr, int len)
    {
        if (ptr == 0 || len == 0 || _dealloc is null) return;
        _dealloc(ptr, len);
    }

    private static void ThrowIfErrorEnvelope(string json, string op, string viewName, int viewVersion)
    {
        if (string.IsNullOrEmpty(json) || !json.StartsWith("{\"error\"", StringComparison.Ordinal))
        {
            return;
        }

        using var doc = JsonDocument.Parse(json);
        var message = doc.RootElement.TryGetProperty("error", out var err) ? err.GetString() : json;
        throw new InvalidOperationException(
            $"WASM {op} for {viewName}/{viewVersion} returned error envelope: {message}");
    }

    public void Dispose()
    {
        _instanceGate.Dispose();
        if (!_borrowedStore) _store?.Dispose();
        _module?.Dispose();
    }

    internal IMvApplyQueryPort? CurrentQueryPortForTesting => CurrentQueryPort.Value;
}

public sealed class WasmMaterializedViewRuntimeOptions
{
    public string ModulePath { get; init; } = string.Empty;
    public WasmMaterializedViewValidationResult? ValidatedModule { get; init; }
    public long StaticMemoryMaximumSizeBytes { get; init; } = 64L * 1024 * 1024;
}
