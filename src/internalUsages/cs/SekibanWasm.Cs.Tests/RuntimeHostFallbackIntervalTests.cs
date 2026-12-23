using Microsoft.Extensions.Configuration;
using Sekiban.Dcb.WasmRuntime.Host;
using Xunit;

namespace SekibanWasm.Cs.Tests;

public class RuntimeHostFallbackIntervalTests
{
    [Theory]
    [InlineData(null, null, 60)]
    [InlineData(null, "0", 0)]
    [InlineData("0", "9", 0)]
    [InlineData("12", "4", 12)]
    [InlineData(null, "5", 5)]
    [InlineData("-1", null, 60)]
    [InlineData("invalid", null, 60)]
    public void ConfigurationKeepsDcbDefaultsAndAllowsOptOut(string? setting, string? alias, int expected)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sekiban:MultiProjection:FallbackCheckIntervalSeconds"] = setting,
            ["SEKIBAN_WASM_MULTIPROJECTION_FALLBACK_CHECK_INTERVAL_SECONDS"] = alias
        }).Build();
        Assert.Equal(expected, RuntimeHostFallbackInterval.Resolve(configuration));
    }
}
