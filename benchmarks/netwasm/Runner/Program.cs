using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Sekiban.Dcb.WasmRuntime.Wasmtime;
using Wasmtime;

if (args[1] is "--host-batch" or "--batch" or "--query" or "--multi")
{
    Contract.Check(args[0], false, false, args[1]);
    return;
}

if (args[1] == "--replay")
{
    Replay.Run(args[0]);
    return;
}

if (args[1] is "--check" or "--check-legacy" or "--restore-peer")
{
    Contract.Check(args[0], args[1] == "--restore-peer", args[1] == "--check-legacy");
    return;
}

var rounds = int.Parse(args[1]);
using var runtime = new WasmtimeRuntime();
using var module = new WasmtimeModuleCache(runtime).GetOrLoad(Path.GetFullPath(args[0]));
using var linker = runtime.CreateLinker();
using var store = new Store(runtime.Engine);
store.SetWasiConfiguration(new WasiConfiguration().WithInheritedStandardError());
using var guest = new WasmtimePrimitiveProjectionInstance(
    store, linker.Instantiate(store, module), "WeatherForecastProjection");

using var process = Process.GetCurrentProcess();
long initialRssBytes = process.WorkingSet64;
long initialBytes = guest.GetLinearMemoryBytes();
for (int i = 0; i < 256; i++)
{
    guest.ApplyEvent("WeatherForecastCreated",
        $$"""{"forecastId":"f{{i}}","location":"Tokyo","temperatureC":{{i%30}},"summary":"sun","createdAt":"2026-01-01T00:00:00Z"}""",
        [], null);
}

var samples = new List<object>();
for (int j = 0; j <= rounds; j++)
{
    var timer = Stopwatch.StartNew();
    for (int i = 0; i < 10240; i++)
    {
        guest.ApplyEvent("WeatherForecastLocationUpdated",
            $$"""{"forecastId":"f{{i%256}}","newLocation":"L{{j}}-{{i}}","updatedAt":"2026-12-13T00:00:00Z"}""",
            [], null);
    }
    timer.Stop();
    string state = guest.SerializeState();
    if (j == 0)
    {
        // A no-op restore would otherwise pass a round-trip comparison.
        guest.ApplyEvent("WeatherForecastLocationUpdated",
            """{"forecastId":"f0","newLocation":"changed","updatedAt":"2026-12-13T00:00:00Z"}""", [], null);
        if (guest.SerializeState() == state) throw new InvalidOperationException("Mutation failed");
        guest.RestoreState(state);
        if (guest.SerializeState() != state) throw new InvalidOperationException("Restore failed");
    }

    using var json = JsonDocument.Parse(state);
    var forecasts = json.RootElement.GetProperty("forecasts");
    if (forecasts.EnumerateObject().Count() != 256) throw new InvalidOperationException("Wrong count");
    for (int i = 0; i < 256; i++)
    {
        var item = forecasts.GetProperty($"f{i}");
        if (item.GetProperty("location").GetString() != $"L{j}-{9984+i}" ||
            item.GetProperty("temperatureC").GetInt32() != i % 30)
            throw new InvalidOperationException($"Unexpected state for f{i} in round {j}");
    }

    process.Refresh();
    samples.Add(new
    {
        ms = timer.Elapsed.TotalMilliseconds,
        rssBytes = process.WorkingSet64,
        linearBytes = guest.GetLinearMemoryBytes(),
        hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state)))
    });
}
Console.WriteLine(JsonSerializer.Serialize(new { initialBytes, initialRssBytes, samples }));
