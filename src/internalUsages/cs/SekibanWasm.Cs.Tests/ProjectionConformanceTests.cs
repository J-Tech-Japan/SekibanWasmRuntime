using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sekiban.Dcb;
using Sekiban.Dcb.Common;
using Sekiban.Dcb.Events;
using Sekiban.Dcb.InMemory;
using Sekiban.Dcb.MaterializedView;
using Sekiban.Dcb.MaterializedView.Sqlite;
using Sekiban.Dcb.MultiProjections;
using Sekiban.Dcb.Orleans.Serialization;
using Sekiban.Dcb.Primitives;
using Sekiban.Dcb.WasmRuntime;
using Sekiban.Dcb.WasmRuntime.Host.MaterializedView;
using Sekiban.Dcb.WasmRuntime.Wasmtime;
using SekibanWasm.Cs.Domain;
using Wasmtime;
using Xunit;

namespace SekibanWasm.Cs.Tests;

public sealed class ProjectionConformanceTests
{
    private const string Name = "stock";
    private const string Service = "conformance";
    private static string FilePath(string ext) => Path.Combine(AppContext.BaseDirectory, "projection-v1", $"stock.{ext}");
    private static readonly byte[] Bytes = Module.ConvertText(File.ReadAllText(FilePath("wat")));
    private static readonly Vector Data = JsonSerializer.Deserialize<Vector>(
        File.ReadAllText(FilePath("json")), JsonSerializerOptions.Web)!;

    private sealed record Input(string Position, Guid Id, string Tag, string Type, int Payload)
    {
        public SerializableEvent Event() => new(JsonSerializer.SerializeToUtf8Bytes(Payload), Position, Id,
            new EventMetadata(Id.ToString(), Type, "conformance"), [Tag], Type);
    }

    private sealed record Cut(int Count, int Total);
    private sealed record TagResult(string Tag, int Before, int After, int Version, int LastEvent);
    private sealed record Redelivery(int Applied, int Rows, int Total);
    private sealed record Vector(string Profile, Input[] Events, Cut Checkpoint, TagResult[] Tags, Cut Final,
        Redelivery StreamRedelivery);

    private sealed class Guest : IDisposable
    {
        private readonly WasmtimeRuntime _runtime = new();
        private readonly Module _module;
        private readonly WasmtimePrimitiveProjectionHost _host;

        public Guest()
        {
            _module = Module.FromBytes(_runtime.Engine, Name, Bytes);
            _host = new WasmtimePrimitiveProjectionHost(_runtime, new WasmtimeModuleCache(_runtime),
                new WasmtimeHostOptions { EnableInstancePooling = false },
                new Dictionary<string, Module> { [Name] = _module });
        }

        public WasmTagStateProjectionPrimitive Tag(string version = "1") => new(_host.CreateInstance(Name), Name, version,
            DomainType.GetDomainTypes().EventTypes, DomainType.GetDomainTypes().JsonSerializerOptions, "Quantity");

        public WasmProjectionActorHost Actor()
        {
            var registry = new WasmProjectorRegistry();
            registry.Register(new WasmModuleRef(Name, "stock.wasm", "wasi-preview1", "1", "1"));
            var domain = DomainType.GetDomainTypes();
            return new WasmProjectionActorHost(_host, registry, domain, domain.JsonSerializerOptions,
                Name, NullLogger.Instance);
        }

        public void Dispose()
        {
            _module.Dispose();
            _runtime.Dispose();
        }
    }

    [Fact]
    public void TagState_BoundedReadThenRestoreWithOverlappingHistory()
    {
        Assert.Equal("projection-v1", Data.Profile);
        Assert.Equal(Data.Events.Select(e => e.Tag).Distinct().Order(), Data.Tags.Select(t => t.Tag).Order());
        using var guest = new Guest();
        foreach (var expected in Data.Tags)
        {
            // The store selects by tag before the accumulator sees the history.
            var history = Data.Events.Where(e => e.Tag == expected.Tag).Reverse().Select(e => e.Event()).ToArray();
            using var first = guest.Tag();
            Assert.True(first.ApplyEvents(history, Data.Events[Data.Checkpoint.Count - 1].Position));
            var checkpoint = first.GetSerializedState();
            Assert.Equal(expected.Before, JsonSerializer.Deserialize<int>(checkpoint.Payload));
            Assert.Equal("1", checkpoint.ProjectorVersion);
            Assert.Equal(Name, checkpoint.TagProjector);
            using var next = guest.Tag();
            Assert.True(next.ApplyState(checkpoint));
            Assert.True(next.ApplyEvents(history, null));
            var state = next.GetSerializedState();
            Assert.Equal(expected.After, JsonSerializer.Deserialize<int>(state.Payload));
            Assert.Equal(expected.Version, state.Version);
            Assert.Equal(Data.Events[expected.LastEvent - 1].Position, state.LastSortedUniqueId);
            Assert.Equal(expected.Tag, $"{state.TagGroup}:{state.TagContent}");
        }
    }

    [Fact]
    public void TagState_FreshAccumulatorReplaysFromOriginAfterVersionChange()
    {
        using var guest = new Guest();
        var expected = Data.Tags[0];
        var history = Data.Events.Where(e => e.Tag == expected.Tag).Select(e => e.Event()).ToArray();
        using var old = guest.Tag();
        Assert.True(old.ApplyEvents(history, Data.Events[Data.Checkpoint.Count - 1].Position));
        var state = old.GetSerializedState();
        using var replacement = guest.Tag("2");
        Assert.True(replacement.ApplyState(state));
        Assert.Equal(0, replacement.Version);
        Assert.Null(replacement.LastSortedUniqueId);
        // The caller must supply the full history. Reset alone does not read the store.
        Assert.True(replacement.ApplyEvents(history.Reverse().ToArray(), null));
        var replay = replacement.GetSerializedState();
        Assert.Equal("2", replay.ProjectorVersion);
        Assert.Equal(expected.Version, replay.Version);
        Assert.Equal(Data.Events[expected.LastEvent - 1].Position, replay.LastSortedUniqueId);
        Assert.Equal(expected.After, JsonSerializer.Deserialize<int>(replay.Payload));
    }

    [Fact]
    public async Task MultiProjection_ColdSnapshotAndTailMatchSingleDelivery()
    {
        var history = Data.Events.Select(e => e.Event()).ToArray();
        await using var snapshot = new MemoryStream();
        using (var guest = new Guest())
        using (var actor = guest.Actor())
        {
            await actor.AddSerializableEventsAsync(history[..Data.Checkpoint.Count], finishedCatchUp: false);
            await CheckActor(actor, Data.Checkpoint);
            Assert.True(await actor.WriteSnapshotToStreamAsync(snapshot, true, default));
        }

        using var fresh = new Guest();
        using var restored = fresh.Actor();
        snapshot.Position = 0;
        Assert.True(await restored.RestoreSnapshotFromStreamAsync(snapshot, default));
        await CheckActor(restored, Data.Checkpoint);
        await restored.AddSerializableEventsAsync(history[Data.Checkpoint.Count..]);
        await CheckActor(restored, Data.Final);
        using var invalid = new MemoryStream("{"u8.ToArray());
        await Assert.ThrowsAsync<JsonException>(() => restored.RestoreSnapshotFromStreamAsync(invalid, default));
        await CheckActor(restored, Data.Final);

        using var replay = fresh.Actor();
        foreach (var ev in history)
            await replay.AddSerializableEventsAsync([ev]);
        await CheckActor(replay, Data.Final);
    }

    private static async Task CheckActor(WasmProjectionActorHost actor, Cut cut)
    {
        var head = await actor.GetStateMetadataAsync();
        var last = Data.Events[cut.Count - 1];
        Assert.Equal(cut.Count, head.UnsafeVersion);
        Assert.Equal(last.Id, head.UnsafeLastEventId);
        Assert.Equal(last.Position, head.UnsafeLastSortableUniqueId);
        using var request = new MemoryStream();
        await using (var gzip = new GZipStream(request, CompressionLevel.Fastest, leaveOpen: true))
            await gzip.WriteAsync("{}"u8.ToArray());
        var result = await actor.ExecuteQueryAsync(new SerializableQueryParameter
        {
            QueryTypeName = "Total", CompressedQueryJson = request.ToArray()
        }, null, null, null, null);
        using var response = new GZipStream(new MemoryStream(result.CompressedResultJson), CompressionMode.Decompress);
        Assert.Equal(cut.Total, await JsonSerializer.DeserializeAsync<int>(response));
    }

    [Fact]
    public async Task MaterializedView_RestartAndRollbackKeepRowsAndPositionTogether()
    {
        var file = Path.GetTempFileName();
        try
        {
            var connection = new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString();
            var history = Data.Events.Select(e => e.Event()).ToArray();
            var tail = history[Data.Checkpoint.Count..];
            Assert.Equal(Data.Checkpoint.Count, await ApplyView(connection, history[..Data.Checkpoint.Count]));
            await using var db = new SqliteConnection(connection);
            await db.OpenAsync();
            await CheckView(db, Data.Checkpoint);

            // Fail the registry write after DML. A split commit would leak a row.
            await using var command = db.CreateCommand();
            command.CommandText = """
                CREATE TRIGGER reject_progress BEFORE UPDATE ON sekiban_mv_registry
                WHEN NEW.current_position <> OLD.current_position
                BEGIN SELECT RAISE(ABORT, 'injected checkpoint failure'); END;
                """;
            await command.ExecuteNonQueryAsync();
            var failure = await Assert.ThrowsAsync<SqliteException>(() => ApplyView(connection, tail));
            Assert.Contains("injected checkpoint failure", failure.Message);
            await CheckView(db, Data.Checkpoint);
            command.CommandText = "DROP TRIGGER reject_progress";
            await command.ExecuteNonQueryAsync();

            Assert.Equal(tail.Length, await ApplyView(connection, tail));
            await CheckView(db, Data.Final);
        }
        finally
        {
            File.Delete(file);
        }
    }

    // Characterization only. A future host need not reproduce a double write.
    [Fact]
    [Trait("Category", "ReferenceObservation")]
    public async Task StreamRedelivery_CompareWithinCallAndAcrossCalls()
    {
        var file = Path.GetTempFileName();
        try
        {
            var connection = new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString();
            var history = Data.Events.Select(e => e.Event()).ToArray();
            Assert.Equal(Data.Final.Count, await ApplyView(connection, [.. history, history[^1]]));
            await using var db = new SqliteConnection(connection);
            await db.OpenAsync();
            await CheckView(db, Data.Final);

            var observation = Data.StreamRedelivery;
            Assert.Equal(observation.Applied, await ApplyView(connection, [history[^1]]));
            await CheckView(db, new Cut(observation.Rows, observation.Total), Data.Final.Count);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static async Task<int> ApplyView(string connection, SerializableEvent[] events)
    {
        using var engine = new Engine();
        using var validation = new Store(engine);
        var module = WasmMaterializedViewContractValidator.ValidateBytes(Name, Bytes,
            [new() { ViewName = Name, LogicalTables = ["changes"], AbiVersion = WasmMvContract.AbiVersion,
                Capabilities = ["query-rows"], ModuleSha256 = WasmtimeModuleCache.ComputeEffectiveModuleSha256(Bytes) }],
            engine, validation);
        using var store = new Store(engine);
        using var guest = new WasmtimeMaterializedViewExecutor(module, engine, store, _ => { },
            NullLogger<WasmtimeMaterializedViewExecutor>.Instance);
        var host = new WasmMvApplyHost(Name, 1, ["changes"], guest, Service);
        var executor = new SqliteMvExecutor(new InMemoryEventStoreFactory(DomainType.GetDomainTypes().EventTypes),
            new SqliteMvRegistryStore(connection),
            Options.Create(new MvOptions
            {
                ServiceId = Service, InitializationMode = MvInitializationMode.CreateOrEnsure, SafeWindowMs = 0
            }), NullLogger<SqliteMvExecutor>.Instance, connection);
        await executor.InitializeAsync(host, Service);
        return await executor.ApplySerializableEventsAsync(host, events, Service);
    }

    private static async Task CheckView(SqliteConnection db, Cut cut, int? lastEvent = null)
    {
        var entry = Assert.Single(await new SqliteMvRegistryStore(db.ConnectionString).GetEntriesAsync(Service, Name, 1));
        Assert.Equal(Data.Events[(lastEvent ?? cut.Count) - 1].Position, entry.CurrentPosition);
        Assert.Equal(cut.Count, entry.AppliedEventVersion);
        Assert.Equal("sekiban_mv_stock_v1_changes", entry.PhysicalTable);
        await using var command = db.CreateCommand();
        command.CommandText = "SELECT COUNT(*), SUM(delta) FROM sekiban_mv_stock_v1_changes";
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(cut.Count, reader.GetInt32(0));
        Assert.Equal(cut.Total, reader.GetInt32(1));
    }
}
