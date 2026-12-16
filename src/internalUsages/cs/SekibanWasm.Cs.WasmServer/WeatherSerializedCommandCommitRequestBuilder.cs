using System.Text.Json;
using Sekiban.Dcb;
using Sekiban.Dcb.Actors;
using Sekiban.Dcb.Commands;
using Sekiban.Dcb.Events;
using Sekiban.Dcb.Queries;
using Sekiban.Dcb.Tags;
using Sekiban.Dcb.WasmRuntime;
using SekibanWasm.Cs.Domain.Weather;

public sealed class WeatherSerializedCommandCommitRequestBuilder : ISekibanCommandCommitRequestBuilder
{
    private readonly ISekibanExecutor _executor;
    private readonly IActorObjectAccessor _actorAccessor;
    private readonly JsonSerializerOptions _jsonOptions;

    public WeatherSerializedCommandCommitRequestBuilder(
        ISekibanExecutor executor,
        IActorObjectAccessor actorAccessor,
        JsonSerializerOptions jsonOptions)
    {
        _executor = executor;
        _actorAccessor = actorAccessor;
        _jsonOptions = jsonOptions;
    }

    public async Task<SerializedCommitRequest> BuildCommitRequestAsync(
        string commandName,
        object command,
        CancellationToken cancellationToken = default) =>
        command switch
        {
            CreateWeatherForecast create => await BuildCreateRequestAsync(create),
            UpdateWeatherForecastLocation update => await BuildUpdateRequestAsync(update),
            DeleteWeatherForecast delete => await BuildDeleteRequestAsync(delete),
            _ => throw new InvalidOperationException($"Unsupported command: {commandName}")
        };

    private async Task<SerializedCommitRequest> BuildCreateRequestAsync(CreateWeatherForecast command)
    {
        var existing = await GetForecastAsync(command.ForecastId);
        if (existing is not null)
        {
            throw new InvalidOperationException($"Weather forecast {command.ForecastId} already exists");
        }

        var evt = new WeatherForecastCreated(
            command.ForecastId,
            command.Location,
            command.TemperatureC,
            command.Summary,
            DateTimeOffset.UtcNow);

        return BuildCommitRequest(
            command.ForecastId,
            evt,
            nameof(WeatherForecastCreated),
            expectedTagVersion: string.Empty);
    }

    private async Task<SerializedCommitRequest> BuildUpdateRequestAsync(UpdateWeatherForecastLocation command)
    {
        var current = await GetForecastAsync(command.ForecastId);
        if (current is null)
        {
            throw new InvalidOperationException($"Weather forecast {command.ForecastId} does not exist");
        }

        if (current.IsDeleted)
        {
            throw new InvalidOperationException($"Weather forecast {command.ForecastId} has been deleted");
        }

        if (current.Location == command.NewLocation)
        {
            return new SerializedCommitRequest([], []);
        }

        var evt = new WeatherForecastLocationUpdated(
            command.ForecastId,
            command.NewLocation,
            DateTimeOffset.UtcNow);

        string expectedTagVersion = await GetExpectedTagVersionAsync(command.ForecastId);
        return BuildCommitRequest(
            command.ForecastId,
            evt,
            nameof(WeatherForecastLocationUpdated),
            expectedTagVersion);
    }

    private async Task<SerializedCommitRequest> BuildDeleteRequestAsync(DeleteWeatherForecast command)
    {
        var current = await GetForecastAsync(command.ForecastId);
        if (current is null)
        {
            throw new InvalidOperationException($"Weather forecast {command.ForecastId} does not exist");
        }

        if (current.IsDeleted)
        {
            throw new InvalidOperationException($"Weather forecast {command.ForecastId} has already been deleted");
        }

        var evt = new WeatherForecastDeleted(command.ForecastId, DateTimeOffset.UtcNow);
        string expectedTagVersion = await GetExpectedTagVersionAsync(command.ForecastId);
        return BuildCommitRequest(
            command.ForecastId,
            evt,
            nameof(WeatherForecastDeleted),
            expectedTagVersion);
    }

    private async Task<WeatherForecastItem?> GetForecastAsync(string forecastId)
    {
        var result = await _executor.QueryAsync(new GetWeatherForecastListQuery
        {
            ForecastId = forecastId,
            IncludeDeleted = true,
            PageSize = 1
        });

        return result.Items.SingleOrDefault();
    }

    private async Task<string> GetExpectedTagVersionAsync(string forecastId)
    {
        // Sekiban.Dcb 10.8.0 reserves existing tags by exact expected-version match.
        string tag = new WeatherForecastTag(forecastId).GetTag();
        var actorResult = await DcbHttp.CaptureAsync(() => _actorAccessor.GetActorAsync<ITagConsistentActorCommon>(tag));
        if (!actorResult.IsSuccess)
        {
            throw new InvalidOperationException($"Weather forecast {forecastId} does not exist");
        }

        var latestSortableResult = await DcbHttp.CaptureAsync(() => actorResult.GetValue().GetLatestSortableUniqueIdAsync());
        if (!latestSortableResult.IsSuccess)
        {
            throw latestSortableResult.GetException();
        }

        string expectedTagVersion = latestSortableResult.GetValue();
        if (string.IsNullOrEmpty(expectedTagVersion))
        {
            throw new InvalidOperationException($"Weather forecast {forecastId} does not exist");
        }

        return expectedTagVersion;
    }

    private SerializedCommitRequest BuildCommitRequest(
        string forecastId,
        object evt,
        string eventPayloadName,
        string expectedTagVersion)
    {
        var tag = new WeatherForecastTag(forecastId).GetTag();
        var eventCandidate = new SerializableEventCandidate(
            Payload: JsonSerializer.SerializeToUtf8Bytes(evt, evt.GetType(), _jsonOptions),
            EventPayloadName: eventPayloadName,
            Tags: [tag]);

        return new SerializedCommitRequest(
            EventCandidates: [eventCandidate],
            ConsistencyTags: [new ConsistencyTagEntry(tag, expectedTagVersion)]);
    }
}
