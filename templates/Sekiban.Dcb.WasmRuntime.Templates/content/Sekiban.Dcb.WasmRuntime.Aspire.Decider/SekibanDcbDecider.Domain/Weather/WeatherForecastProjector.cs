using Sekiban.Dcb.Events;
using Sekiban.Dcb.Tags;

namespace SekibanDcbDecider.Domain.Weather;

// Tag projector — pure state transition (event -> state) for a single forecast.
public record WeatherForecastProjector : ITagProjector<WeatherForecastProjector>
{
    public static string ProjectorVersion => "v1";
    public static string ProjectorName => "WeatherForecastProjector";

    public static ITagStatePayload Project(ITagStatePayload current, Event ev) => Apply(current, ev.Payload);

    public static ITagStatePayload Apply(ITagStatePayload current, IEventPayload eventPayload)
    {
        if (current is EmptyTagStatePayload)
        {
            return eventPayload switch
            {
                WeatherForecastCreated created => new WeatherForecastState(
                    created.ForecastId,
                    created.Location,
                    created.TemperatureC,
                    created.Summary,
                    created.CreatedAt),
                _ => current
            };
        }

        var state = current as WeatherForecastState ?? WeatherForecastState.Empty;

        return eventPayload switch
        {
            WeatherForecastCreated created => new WeatherForecastState(
                created.ForecastId,
                created.Location,
                created.TemperatureC,
                created.Summary,
                created.CreatedAt),
            WeatherForecastLocationUpdated updated => state with { Location = updated.NewLocation },
            WeatherForecastDeleted deleted => state with { IsDeleted = true, DeletedAt = deleted.DeletedAt },
            _ => state
        };
    }
}
