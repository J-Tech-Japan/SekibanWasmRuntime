using System.Text.Json;
using System.Text.Json.Serialization;
using SekibanWasm.Cs.Domain.Weather;

namespace Probe;

internal record Filter(string? LocationFilter = null, string? ForecastId = null, bool IncludeDeleted = false);
internal record CountResult(int Count);

[JsonSerializable(typeof(Filter))]
[JsonSerializable(typeof(CountResult))]
[JsonSerializable(typeof(List<WeatherForecastItem>))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true)]
internal partial class QueryJson : JsonSerializerContext { }

public static partial class ReplayExports
{
    private static IEnumerable<WeatherForecastItem> SelectItems(string json)
    {
        var filter = string.IsNullOrWhiteSpace(json) ? new Filter()
            : JsonSerializer.Deserialize(json, QueryJson.Default.Filter) ?? new Filter();
        return state!.Forecasts.Values.Where(f =>
            (filter.IncludeDeleted || !f.IsDeleted) &&
            (string.IsNullOrWhiteSpace(filter.ForecastId) || f.ForecastId == filter.ForecastId) &&
            (string.IsNullOrEmpty(filter.LocationFilter) ||
                f.Location.Contains(filter.LocationFilter, StringComparison.OrdinalIgnoreCase)));
    }

    public static partial long ExecuteQuery(int id, int k, int kl, int v, int vl)
    {
        Check(id);
        if (state == null || Read(k, kl) != "GetWeatherForecastCountQuery") return Write("null"u8.ToArray());
        var result = new CountResult(SelectItems(Read(v, vl)).Count());
        return Write(JsonSerializer.SerializeToUtf8Bytes(result, QueryJson.Default.CountResult));
    }

    public static partial long ExecuteListQuery(int id, int k, int kl, int v, int vl)
    {
        Check(id);
        if (state == null || Read(k, kl) is not ("GetWeatherForecastListQuery" or "WeatherForecastListQuery"))
            return Write("[]"u8.ToArray());
        var list = SelectItems(Read(v, vl)).OrderByDescending(f => f.CreatedAt).ToList();
        return Write(JsonSerializer.SerializeToUtf8Bytes(list, QueryJson.Default.ListWeatherForecastItem));
    }
}
