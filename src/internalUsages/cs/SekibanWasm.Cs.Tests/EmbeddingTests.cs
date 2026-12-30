using Sekiban.Dcb.Common;
using Sekiban.Dcb.Events;
using SekibanWasm.Cs.Domain.Weather;
using DcbEvent = Sekiban.Dcb.Events.Event;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Sekiban.Dcb.InMemory;
using Sekiban.Dcb.MaterializedView;
using Sekiban.Dcb.WasmRuntime.Host;
using Sekiban.Dcb.WasmRuntime.Host.MaterializedView;
using Sekiban.Dcb.WasmRuntime.Wasmtime;
using SekibanWasm.Cs.Domain;
using Wasmtime;
using Xunit;

namespace SekibanWasm.Cs.Tests;

public class EmbeddingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NetWasmSeedImportSupportsBothLinkerPaths(bool callerOwned)
    {
        using var runtime = new WasmtimeRuntime();
        using var linker = callerOwned ? new Linker(runtime.Engine) : runtime.CreateLinker();
        if (callerOwned) WasmtimeRuntime.DefineSekibanImports(linker);
        using var module = Module.FromText(runtime.Engine, "netwasm-seed", """
            (module
              (import "cm32p2|netwasm:runtime/random@1" "get-random-u64" (func $random (result i64)))
              (func (export "seed") (result i64) call $random))
            """);
        using var store = new Store(runtime.Engine);
        var seed = linker.Instantiate(store, module).GetFunction<long>("seed")!;
        Assert.True(Enumerable.Range(0, 4).Select(_ => seed()).Distinct().Count() > 1);
    }

    [Fact]
    public void CallerOwnsDeadlineMemoryAndGuestEnvironment()
    {
        using var engine = new Engine(new Config().WithEpochInterruption(true));
        using var linker = new Linker(engine);
        WasmtimeRuntime.DefineSekibanImports(linker);
        using var module = Module.FromText(engine, "bounded", """
            (module
              (import "wasi_snapshot_preview1" "environ_sizes_get" (func $env (param i32 i32) (result i32)))
              (memory (export "memory") 1)
              (func (export "count") (result i32)
                i32.const 0 i32.const 4 call $env drop i32.const 0 i32.load)
              (func (export "grow") (result i32) i32.const 1 memory.grow)
              (func (export "spin") (loop $loop br $loop)))
            """);
        const string key = "SEKIBAN_WASM_EMBEDDING_TEST";
        var previous = Environment.GetEnvironmentVariable(key);
        try
        {
            Environment.SetEnvironmentVariable(key, "private");
            foreach (var options in new[] { new WasmtimeHostOptions(),
                new WasmtimeHostOptions { IncludeHostEnvironmentByPrefix = true, HostEnvironmentPrefixes = [key] } })
            {
                using var store = new Store(engine);
                store.SetLimits(65536);
                store.SetEpochDeadline(1);
                store.SetWasiConfiguration(new WasiConfiguration().WithEnvironmentVariables(
                    options.ResolveGuestEnvironmentVariables().Select(p => (p.Key, p.Value))));
                var instance = linker.Instantiate(store, module);
                Assert.Equal(options.IncludeHostEnvironmentByPrefix ? 1 : 0, instance.GetFunction<int>("count")!());
                Assert.Equal(-1, instance.GetFunction<int>("grow")!());
                engine.IncrementEpoch();
                Assert.Throws<TrapException>(() => instance.GetAction("spin")!());
            }
        }
        finally { Environment.SetEnvironmentVariable(key, previous); }
    }

    [Fact]
    public void CachePinsIdentityAndHashesEffectiveCore()
    {
        using var runtime = new WasmtimeRuntime();
        var cache = new WasmtimeModuleCache(runtime);
        var core = Module.ConvertText("(module)");
        byte[] component = [0,97,115,109,13,0,1,0,1,8, ..core];
        Assert.Equal(WasmtimeModuleCache.ComputeEffectiveModuleSha256(core),
            WasmtimeModuleCache.ComputeEffectiveModuleSha256(component));
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, core);
            var fromDisk = cache.ReadEffectiveModuleBytes(path, File.ReadAllBytes(path));
            Assert.Equal(core, fromDisk);
            Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(fromDisk)),
                WasmtimeModuleCache.ComputeEffectiveModuleSha256(core));
            Assert.Equal(cache.GetOrLoad(path).Exports.Count, cache.GetOrLoad("core", core).Exports.Count);
        }
        finally { File.Delete(path); }
        var compiled = cache.GetOrLoad("projection", Module.ConvertText("""
            (module (memory (export "memory") 1)
              (func (export "alloc") (param i32) (result i32) i32.const 100)
              (func (export "create_instance") (param i32 i32) (result i32) i32.const 1))
            """));
        using var host = new WasmtimePrimitiveProjectionHost(runtime, cache, new WasmtimeHostOptions(),
            new Dictionary<string, Module> { ["records"] = compiled });
        using var projection = host.CreateInstance("records");
        Assert.Same(cache.GetOrLoad("tenant:1", component), cache.GetOrLoad("tenant:1", component));
        Assert.Throws<InvalidOperationException>(() => cache.GetOrLoad("tenant:1", Module.ConvertText("(module (func))")));
    }

    [Fact]
    public async Task SqlBoundToServiceTableAndPhase()
    {
        var policy = new ServiceBoundSqlPolicy("a", [new("alpha", 1, ["records"])]);
        var table = MvPhysicalName.Resolve(new MvOptions(), "alpha", 1, "records");
        async Task<bool> Allowed(string sql, string service = "a") =>
            (await policy.EvaluateAsync(new MvSqlStatementContext(service, "alpha", 1, MvSqlStatementPhase.Apply,
                [new MvTable("records", table, "alpha", 1)], sql, [new("id", MvParamKind.Int32, "1")]) { Origin = MvSqlStatementOrigin.ProjectorApply })).IsAllowed;
        var insert = $"INSERT INTO {table} (id) VALUES (@id)";
        Assert.True(await Allowed(insert));
        Assert.False(await Allowed(insert, "b"));
        foreach (var sql in new[] { insert + "; DROP TABLE x", $"CREATE TABLE IF NOT EXISTS {table} (id INT)",
            "DELETE FROM sekiban_mv_registry WHERE id=1", "UPDATE pg_catalog.pg_class SET id=1 WHERE id=2",
            $"INSERT INTO {table} (id) SELECT id FROM other", "INSERT INTO other (id) VALUES (@id)" })
            Assert.False(await Allowed(sql));
    }

    [Fact]
    public void CallbackChecksTheWholeLimitAgainstTheRequestedRowCount()
    {
        const string sql = "SELECT id FROM sekiban_mv_alpha_v1_records LIMIT ";
        var context = new WasmMvQueryCallbackContext("a", "alpha", 1,
            [new MvTable("records", "sekiban_mv_alpha_v1_records", "alpha", 1)]);
        foreach (var limit in new[] { "20", "2 + 1", "2147483648", "0" })
        {
            Assert.Throws<WasmMvQueryPolicyException>(() =>
                WasmMvSqlStatementPolicy.ValidateQuery(context, sql + limit, [], 2));
            Assert.Throws<WasmMvQueryPolicyException>(() =>
                WasmMvSqlStatementPolicy.EnsureBoundedQuery(sql + limit, 2));
        }
        WasmMvSqlStatementPolicy.ValidateQuery(context, sql + "20;", [], 20);
        Assert.Equal(sql + "20;", WasmMvSqlStatementPolicy.EnsureBoundedQuery(sql + "20;", 20));
    }

    private static string Physical(string view) => MvPhysicalName.Resolve(new MvOptions(), view, 1, "records");

    private static WasmMaterializedViewValidationResult Guest(Engine engine, string view)
    {
        var metadata = JsonSerializer.Serialize(new[] { new WasmMvMetadataDto
        {
            AbiVersion = WasmMvContract.AbiVersion, Capabilities = ["query-rows"],
            ViewName = view, ViewVersion = 1, LogicalTables = ["records"]
        }});
        var batch = JsonSerializer.Serialize(new WasmMvStatementBatchDto
        {
            Statements = [new() { Sql = $"CREATE TABLE IF NOT EXISTS {Physical(view)} (id INT PRIMARY KEY);" }]
        });
        var apply = JsonSerializer.Serialize(new WasmMvStatementBatchDto
        {
            Statements = [new()
            {
                Sql = $"INSERT INTO {Physical(view)} (id) VALUES (@id)",
                Parameters = [new() { Name = "id", Kind = WasmMvParamKind.Int32, ValueJson = view == "alpha" ? "1" : "2" }]
            }]
        });
        var bytes = Module.ConvertText($$"""
            (module (memory (export "memory") 1)
              (data (i32.const 100) "{{metadata.Replace("\"","\\\"")}}")
              (data (i32.const 3000) "{{batch.Replace("\"","\\\"")}}")
              (data (i32.const 5000) "{{apply.Replace("\"","\\\"")}}")
              (func (export "alloc") (param i32) (result i32) i32.const 8000)
              (func (export "dealloc") (param i32 i32))
              (func (export "mv_metadata") (result i64) i64.const {{(100L << 32) | (uint)metadata.Length}})
              (func (export "mv_initialize") (param i32 i32 i32 i32 i32) (result i64) i64.const {{(3000L << 32) | (uint)batch.Length}})
              (func (export "mv_apply_event") (param i32 i32 i32 i32 i32 i32 i32) (result i64) i64.const {{(5000L << 32) | (uint)apply.Length}}))
            """);
        using var validation = new Store(engine);
        validation.SetLimits(65536);
        validation.SetEpochDeadline(1);
        return WasmMaterializedViewContractValidator.ValidateBytes(view, bytes,
            [new() { ViewName = view, LogicalTables = ["records"], AbiVersion = WasmMvContract.AbiVersion,
                Capabilities = ["query-rows"], ModuleSha256 = WasmtimeModuleCache.ComputeEffectiveModuleSha256(bytes) }],
            engine, validation);
    }

    [Fact]
    public async Task MaterializedViewDeadlineIsRearmedOnBorrowedStore()
    {
        using var engine = new Engine(new Config().WithEpochInterruption(true));
        using var store = new Store(engine);
        store.SetLimits(65536);
        int calls = 0;
        using (var guest = new WasmtimeMaterializedViewExecutor(Guest(engine, "alpha"), engine, store,
            s => s.SetEpochDeadline(++calls == 1 ? 1UL : 0UL), NullLogger<WasmtimeMaterializedViewExecutor>.Instance))
        {
            Assert.Single(await guest.GetMetadataAsync());
            await Assert.ThrowsAsync<TrapException>(() => guest.GetMetadataAsync());
        }
        store.SetEpochDeadline(1);
        Assert.Equal(2, calls);
    }

    [PostgresIntegrationFact]
    public async Task TwoModulesAndDatabasesInOneProcess()
    {
        var connection = Environment.GetEnvironmentVariable(PostgresIntegrationFactAttribute.ConnectionStringEnvironmentVariable)!;
        await using var admin = new NpgsqlConnection(connection);
        await admin.OpenAsync();
        using var engine = new Engine(new Config().WithEpochInterruption(true));
        var names = new[] { "alpha", "beta" };
        var databases = names.ToDictionary(n => n, _ => $"swr_{Guid.NewGuid():N}");
        string Connection(string view) => new NpgsqlConnectionStringBuilder(connection)
            { Database = databases[view], Pooling = false }.ConnectionString;
        var stores = new List<Store>();
        var guests = new List<WasmtimeMaterializedViewExecutor>();
        var services = new Dictionary<string, EmbeddedMaterializedViews>();
        try
        {
            foreach (var view in names)
            {
                await new NpgsqlCommand($"CREATE DATABASE {databases[view]}", admin).ExecuteNonQueryAsync();
                var store = new Store(engine);
                stores.Add(store);
                store.SetLimits(65536);
                var guest = new WasmtimeMaterializedViewExecutor(Guest(engine, view), engine, store,
                    s => s.SetEpochDeadline(1), NullLogger<WasmtimeMaterializedViewExecutor>.Instance);
                guests.Add(guest);
                services.Add(view, new EmbeddedMaterializedViews(view, Connection(view),
                    new InMemoryEventStoreFactory(DomainType.GetDomainTypes().EventTypes), guest,
                    NullLoggerFactory.Instance, MvInitializationMode.CreateOrEnsure));
            }
            await Task.WhenAll(names.Select(view => services[view].InitializeAsync(view, 1)));
            foreach (var view in names)
            {
                var ev = CreateWeatherEvent(DomainType.GetDomainTypes().EventTypes, DateTime.UtcNow);
                Assert.Equal(1, await services[view].ApplyAsync(view, 1, [ev]));
                await using var db = new NpgsqlConnection(Connection(view));
                await db.OpenAsync();
                foreach (var other in names)
                    Assert.Equal(view == other, await new NpgsqlCommand($"SELECT to_regclass('{Physical(other)}') IS NOT NULL", db).ExecuteScalarAsync());
                Assert.Equal(view == "alpha" ? 1 : 2, await new NpgsqlCommand($"SELECT id FROM {Physical(view)}", db).ExecuteScalarAsync());
                Assert.Equal(view, await new NpgsqlCommand("SELECT service_id FROM sekiban_mv_registry", db).ExecuteScalarAsync());
            }
        }
        finally
        {
            foreach (var guest in guests) guest.Dispose();
            foreach (var store in stores) store.Dispose();
            foreach (var db in databases.Values)
                await new NpgsqlCommand($"DROP DATABASE IF EXISTS {db}", admin).ExecuteNonQueryAsync();
        }
    }

    private static SerializableEvent CreateWeatherEvent(
        Sekiban.Dcb.Domains.IEventTypes eventTypes,
        DateTime timestamp)
    {
        var eventId = Guid.NewGuid();
        return new DcbEvent(
                new WeatherForecastCreated(
                    $"forecast-{eventId:N}",
                    "embedding",
                    20,
                    "Sunny",
                    new DateTimeOffset(timestamp, TimeSpan.Zero)),
                SortableUniqueId.Generate(timestamp, eventId),
                nameof(WeatherForecastCreated),
                eventId,
                new EventMetadata("embedding", "embedding", "test"),
                [])
            .ToSerializableEvent(eventTypes);
    }
}
