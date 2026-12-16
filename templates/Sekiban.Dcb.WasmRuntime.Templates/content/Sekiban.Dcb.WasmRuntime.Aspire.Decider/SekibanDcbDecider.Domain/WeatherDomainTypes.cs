using SekibanDcbDecider.Domain.Weather;
using Sekiban.Dcb.Domains;

namespace SekibanDcbDecider.Domain;

// The guest needs only the event payload codecs. Both projectors consume payloads directly.
public static class WeatherDomainTypes
{
    public static AotEventTypes CreateWasmEventTypes()
    {
        var builder = new AotDomainTypesBuilder(DomainJsonContext.Default.Options);

        builder.EventTypes.Register(
            nameof(WeatherForecastCreated),
            DomainJsonContext.Default.WeatherForecastCreated);
        builder.EventTypes.Register(
            nameof(WeatherForecastLocationUpdated),
            DomainJsonContext.Default.WeatherForecastLocationUpdated);
        builder.EventTypes.Register(
            nameof(WeatherForecastDeleted),
            DomainJsonContext.Default.WeatherForecastDeleted);

        return builder.EventTypes;
    }
}
