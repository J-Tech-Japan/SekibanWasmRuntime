using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sekiban.Dcb.Events;
using Sekiban.Dcb.MaterializedView;
using Sekiban.Dcb.MaterializedView.Postgres;
using Sekiban.Dcb.ServiceId;
using Sekiban.Dcb.Storage;

namespace Sekiban.Dcb.WasmRuntime.Host.MaterializedView;

/// <summary>One service, database and Wasm executor. The caller owns the executor and
/// its dedicated store. Do not share database credentials or stores between tenants.</summary>
public sealed class EmbeddedMaterializedViews
{
    private readonly WasmMvApplyHostFactory _hosts;
    private readonly IMvExecutor _executor;
    private readonly string _serviceId;

    public EmbeddedMaterializedViews(
        string serviceId, string connectionString, IEventStoreFactory eventStoreFactory,
        WasmtimeMaterializedViewExecutor guest, ILoggerFactory loggerFactory,
        MvInitializationMode mode = MvInitializationMode.VerifyAndExecute)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        _serviceId = new FixedServiceIdProvider(serviceId).GetCurrentServiceId();
        if (_serviceId == DefaultServiceIdProvider.DefaultServiceId)
            throw new ArgumentException("An explicit service ID is required.", nameof(serviceId));
        var views = guest.BindService();
        _hosts = new WasmMvApplyHostFactory(guest, views, _serviceId);
        var options = new MvOptions
        {
            ServiceId = _serviceId,
            InitializationMode = mode,
            SqlStatementPolicyMode = MvSqlStatementPolicyMode.Enforced,
            SqlStatementPolicy = new ServiceBoundSqlPolicy(_serviceId, views)
        };
        var inner = new PostgresMvExecutor(eventStoreFactory, new PostgresMvRegistryStore(connectionString),
            Options.Create(options), loggerFactory.CreateLogger<PostgresMvExecutor>(), connectionString);
        _executor = mode == MvInitializationMode.CreateOrEnsure
            ? CreateOrEnsureMvInitializationGate.Wrap(inner)
            : inner;
    }

    public Task InitializeAsync(string view, int version, CancellationToken ct = default) =>
        _executor.InitializeAsync(_hosts.Create(view, version), _serviceId, ct);

    public Task<MvCatchUpResult> CatchUpOnceAsync(string view, int version, CancellationToken ct = default) =>
        _executor.CatchUpOnceAsync(_hosts.Create(view, version), _serviceId, ct);

    public Task<int> ApplyAsync(string view, int version, IReadOnlyList<SerializableEvent> events,
        CancellationToken ct = default) =>
        _executor.ApplySerializableEventsAsync(_hosts.Create(view, version), events, _serviceId, ct);
}
