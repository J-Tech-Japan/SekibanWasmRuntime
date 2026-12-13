using Sekiban.Dcb;
using Sekiban.Dcb.Common;
using Sekiban.Dcb.Events;
using Sekiban.Dcb.MultiProjections;
using Sekiban.Dcb.Tags;

namespace SekibanWasm.Cs.Domain.Weather;

public record WeatherForecastMultiProjection : IMultiProjector<WeatherForecastMultiProjection>
{
    public Dictionary<string, WeatherForecastItem> Forecasts { get; init; } = new();

    public static string MultiProjectorName => "WeatherForecastMultiProjection";
    public static string MultiProjectorVersion => "1.0.0";

    public static WeatherForecastMultiProjection GenerateInitialPayload() => new();

    public static WeatherForecastMultiProjection Project(
        WeatherForecastMultiProjection payload,
        Event ev,
        List<ITag> tags,
        DcbDomainTypes domainTypes,
        SortableUniqueId safeWindowThreshold) =>
        Apply(payload, ev, reuse: false);

    /// <summary>
    /// Only for a caller with exclusive ownership of the dictionary. Retaining a
    /// prior state reference across this call would expose subsequent changes.
    /// </summary>
    public void ApplyOwned(Event ev) => Apply(this, ev, reuse: true);

    private static WeatherForecastMultiProjection Apply(
        WeatherForecastMultiProjection payload, Event ev, bool reuse)
    {
        var forecastId = ev.Payload switch
        {
            WeatherForecastCreated created => created.ForecastId,
            WeatherForecastLocationUpdated updated => updated.ForecastId,
            WeatherForecastDeleted deleted => deleted.ForecastId,
            _ => null
        };

        if (string.IsNullOrEmpty(forecastId))
        {
            return payload;
        }

        var updatedForecasts = reuse
            ? payload.Forecasts
            : new Dictionary<string, WeatherForecastItem>(payload.Forecasts);

        WeatherForecastItem? result = ev.Payload switch
        {
            WeatherForecastCreated created => new WeatherForecastItem(
                created.ForecastId,
                created.Location,
                created.TemperatureC,
                created.Summary,
                created.CreatedAt),
            WeatherForecastLocationUpdated updated when updatedForecasts.TryGetValue(forecastId, out var existing) =>
                existing with { Location = updated.NewLocation },
            WeatherForecastDeleted deleted when updatedForecasts.TryGetValue(forecastId, out var existing) =>
                existing with { IsDeleted = true, DeletedAt = deleted.DeletedAt },
            _ => updatedForecasts.TryGetValue(forecastId, out var existing) ? existing : null
        };

        if (result != null)
        {
            updatedForecasts[forecastId] = result;
        }

        return reuse ? payload : payload with { Forecasts = updatedForecasts };
    }
}
