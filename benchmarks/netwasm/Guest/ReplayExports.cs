using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sekiban.Dcb.Events;
using SekibanWasm.Cs.Domain.Weather;

namespace Probe;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WeatherForecastCreated))]
[JsonSerializable(typeof(WeatherForecastLocationUpdated))]
[JsonSerializable(typeof(WeatherForecastMultiProjection))]
internal partial class WeatherJson : JsonSerializerContext { }

// A single projection per Wasm store, matching the benchmark runner's lifetime.
public static partial class ReplayExports
{
    private static WeatherForecastMultiProjection? state;

    private static string Read(int ptr, int size) =>
        Marshal.PtrToStringUTF8((IntPtr)ptr, size) ?? throw new InvalidOperationException();

    private static WeatherForecastMultiProjection RequireState(int id) =>
        id == 1 && state != null ? state : throw new InvalidOperationException();

    public static partial int Alloc(int size) => (int)Marshal.AllocHGlobal(size);

    public static partial void Dealloc(int ptr, int size) => Marshal.FreeHGlobal((IntPtr)ptr);

    public static partial int CreateInstance(int ptr, int size)
    {
        if (state != null || Read(ptr, size) != "WeatherForecastProjection") return -1;
        state = WeatherForecastMultiProjection.GenerateInitialPayload();
        return 1;
    }

    public static partial void ApplyEvent(int id, int k, int kl, int v, int vl)
    {
        var current = RequireState(id);
        var kind = Read(k, kl);
        var json = Read(v, vl);
        IEventPayload payload = kind switch
        {
            nameof(WeatherForecastCreated) =>
                JsonSerializer.Deserialize(json, WeatherJson.Default.WeatherForecastCreated)!,
            nameof(WeatherForecastLocationUpdated) =>
                JsonSerializer.Deserialize(json, WeatherJson.Default.WeatherForecastLocationUpdated)!,
            _ => throw new InvalidOperationException("Unsupported benchmark event")
        };

        // This projector only reads the payload. Do not generalize these inputs to other projectors.
        var ev = new Event(payload, "", kind, Guid.Empty, new EventMetadata("", kind, "wasm"), []);
        state = WeatherForecastMultiProjection.Project(current, ev, [], null!, default!);
    }

    public static partial long SerializeState(int id)
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(
            RequireState(id), WeatherJson.Default.WeatherForecastMultiProjection);
        var ptr = Alloc(data.Length);
        Marshal.Copy(data, 0, (IntPtr)ptr, data.Length);
        return ((long)ptr << 32) | (uint)data.Length;
    }

    public static partial void RestoreState(int id, int ptr, int size)
    {
        RequireState(id);
        state = JsonSerializer.Deserialize(Read(ptr, size), WeatherJson.Default.WeatherForecastMultiProjection)
            ?? throw new InvalidOperationException("Invalid weather snapshot");
    }
}
