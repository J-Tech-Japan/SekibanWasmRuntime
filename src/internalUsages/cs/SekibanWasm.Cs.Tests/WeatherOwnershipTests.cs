using Sekiban.Dcb.Events;
using SekibanWasm.Cs.Domain.Weather;
using Xunit;

namespace SekibanWasm.Cs.Tests;

public class WeatherOwnershipTests
{
    [Fact]
    public void Owned_replay_matches_project_without_changing_previous_snapshots()
    {
        var initial = WeatherForecastMultiProjection.GenerateInitialPayload();
        var owned = WeatherForecastMultiProjection.GenerateInitialPayload();
        var dictionary = owned.Forecasts;
        var now = DateTimeOffset.UnixEpoch;
        Event Wrap(IEventPayload payload) =>
            new(payload, "", "", Guid.Empty, new EventMetadata("", "", "wasm"), []);

        WeatherForecastMultiProjection Compare(WeatherForecastMultiProjection prior, IEventPayload payload)
        {
            var ev = Wrap(payload);
            var next = WeatherForecastMultiProjection.Project(prior, ev, [], null!, default!);
            owned.ApplyOwned(ev);
            Assert.Same(dictionary, owned.Forecasts);
            Assert.Equal(next.Forecasts["id"], owned.Forecasts["id"]);
            return next;
        }

        var created = Compare(initial, new WeatherForecastCreated("id", "Tokyo", 20, "Sunny", now));
        var moved = Compare(created, new WeatherForecastLocationUpdated("id", "Kyoto", now));
        var deleted = Compare(moved, new WeatherForecastDeleted("id", now));
        var replaced = Compare(deleted, new WeatherForecastCreated("id", "Osaka", 22, "Rain", now));
        Assert.Empty(initial.Forecasts);
        Assert.Equal("Tokyo", created.Forecasts["id"].Location);
        Assert.Equal("Kyoto", moved.Forecasts["id"].Location);
        Assert.False(moved.Forecasts["id"].IsDeleted);
        Assert.True(deleted.Forecasts["id"].IsDeleted);
        Assert.False(replaced.Forecasts["id"].IsDeleted);
        Assert.Single(owned.Forecasts);
    }
}
