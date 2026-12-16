using Sekiban.Dcb.WasmRuntime;
using Xunit;

namespace SekibanWasm.Cs.Tests;

public class ManifestMultiProjectorTypesTests
{
    [Fact]
    public void Deserialize_ShouldWrapGuestJsonForQueryMappedProjector()
    {
        var types = new ManifestMultiProjectorTypes([
            ("WeatherForecastMultiProjection", "1.0.0")
        ]);

        var result = types.Deserialize(
            "WeatherForecastMultiProjection",
            domainTypes: null!,
            safeWindowThreshold: "20260316010101000000000000000000",
            data: """{"items":[],"totalCount":0}"""u8.ToArray());

        var payload = Assert.IsType<WasmProjectionPayload>(result);
        Assert.Equal("WeatherForecastMultiProjection", payload.ProjectorName);
        Assert.Contains("totalCount", payload.StateJson);
    }

    [Fact]
    public void Deserialize_ShouldFailForUnregisteredProjector()
    {
        var types = new ManifestMultiProjectorTypes([
            ("WeatherForecastMultiProjection", "1.0.0")
        ]);

        var error = Assert.Throws<Exception>(() => types.Deserialize(
            "MissingProjection",
            domainTypes: null!,
            safeWindowThreshold: "20260316010101000000000000000000",
            data: "{}"u8.ToArray()));
        Assert.Contains("Projector not found", error.Message);
    }
}
