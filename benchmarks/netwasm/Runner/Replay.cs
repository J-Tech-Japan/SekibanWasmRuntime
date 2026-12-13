using System.Text.Json;
using Sekiban.Dcb.WasmRuntime.Wasmtime;
using Wasmtime;

internal static class Replay
{
    public static void Run(string file)
    {
        using var runtime = new WasmtimeRuntime();
        using var module = new WasmtimeModuleCache(runtime).GetOrLoad(Path.GetFullPath(file));
        using var linker = runtime.CreateLinker();
        using var input = JsonDocument.Parse(Console.In.ReadToEnd());
        var results = new List<List<string>>();
        foreach (var stream in input.RootElement.EnumerateArray())
        {
            var name = stream.GetProperty("projector").GetString()!;
            using var store = new Store(runtime.Engine);
            store.SetWasiConfiguration(new WasiConfiguration().WithInheritedStandardError());
            using var guest = new WasmtimePrimitiveProjectionInstance(store, linker.Instantiate(store, module), name);
            var initial = guest.SerializeState();
            var states = new List<string> { initial };
            foreach (var item in stream.GetProperty("events").EnumerateArray())
            {
                var type = item.GetProperty("type").GetString()!;
                guest.ApplyEvent(type, item.GetProperty("payload").GetRawText(), [], null);
                var state = guest.SerializeState();
                guest.RestoreState(initial);
                if (guest.SerializeState() != initial)
                    throw new InvalidOperationException($"Reset failed for {name} after {type}");
                var snapshot = stream.TryGetProperty("pascalWeather", out var pascal) && pascal.GetBoolean()
                    ? state.Replace("\"forecasts\":", "\"Forecasts\":").Replace("\"forecastId\":", "\"ForecastId\":")
                    : state;
                guest.RestoreState(snapshot);
                if (guest.SerializeState() != state)
                    throw new InvalidOperationException($"Restore failed for {name} after {type}");
                states.Add(state);
            }
            results.Add(states);
        }
        Console.WriteLine(JsonSerializer.Serialize(results));
    }
}
