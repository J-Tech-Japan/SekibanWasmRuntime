using System.Text.Json;
using Sekiban.Dcb.WasmRuntime.Wasmtime;
using Wasmtime;

internal static class Contract
{
    public static void Check(string file)
    {
        using var runtime = new WasmtimeRuntime();
        using var module = new WasmtimeModuleCache(runtime).GetOrLoad(Path.GetFullPath(file));
        using var linker = runtime.CreateLinker();
        var snapshots = new List<string>();
        const string created = """{"forecastId":"a","location":"Tokyo","temperatureC":23,"summary":"sun","createdAt":"2026-01-01T00:00:00Z"}""";
        foreach (var name in new[] { "WeatherForecastProjection", "WeatherForecastProjector", "RoomProjector",
                     "ReservationProjector", "ApprovalRequestProjector", "RoomReservationsProjector",
                     "RoomDailyActivityProjector", "UserAccessProjector", "UserDirectoryProjector",
                     "UserMonthlyReservationProjector", "EquipmentTypeProjector" })
        {
            using var store = new Store(runtime.Engine);
            store.SetWasiConfiguration(new WasiConfiguration().WithInheritedStandardError());
            var instance = linker.Instantiate(store, module);
            using var guest = new WasmtimePrimitiveProjectionInstance(store, instance, name);
            var initial = guest.SerializeState();
            snapshots.Add(initial);
            if (name == "WeatherForecastProjection")
            {
                // Call directly so a missing or failing export cannot fall back to single-event replay.
                var bytes = JsonSerializer.SerializeToUtf8Bytes(new[]
                {
                    new { eventType = "WeatherForecastCreated", payloadJson = created },
                    new { eventType = "WeatherForecastLocationUpdated", payloadJson =
                        """{"forecastId":"a","newLocation":"Osaka","updatedAt":"2026-01-02T00:00:00Z"}""" }
                });
                var ptr = instance.GetFunction<int, int>("alloc")!(bytes.Length);
                try
                {
                    bytes.CopyTo(instance.GetMemory("memory")!.GetSpan(ptr, bytes.Length));
                    // Both guests allocate id 1 first in a fresh store.
                    if (instance.GetFunction<int, int, int, int>("apply_events_batch")!(1, ptr, bytes.Length) != 2)
                        throw new InvalidOperationException("Batch failed");
                }
                finally
                {
                    instance.GetAction<int, int>("dealloc")!(ptr, bytes.Length);
                }
                const string filter = """{"locationFilter":"osaka"}""";
                var count = guest.ExecuteQuery("GetWeatherForecastCountQuery", filter);
                var list = guest.ExecuteListQuery("GetWeatherForecastListQuery", filter);
                using var result = JsonDocument.Parse(list);
                using var total = JsonDocument.Parse(count);
                if (total.RootElement.GetProperty("count").GetInt32() != 1 ||
                    result.RootElement.GetArrayLength() != 1 ||
                    result.RootElement[0].GetProperty("location").GetString() != "Osaka")
                    throw new InvalidOperationException("Unexpected query results");
                snapshots.Add(count);
                snapshots.Add(list);
                var saved = guest.SerializeState();
                guest.ApplyEvent("WeatherForecastDeleted",
                    """{"forecastId":"a","deletedAt":"2026-01-03T00:00:00Z"}""", [], null);
                using var after = JsonDocument.Parse(guest.ExecuteQuery("GetWeatherForecastCountQuery", "{}"));
                if (after.RootElement.GetProperty("count").GetInt32() != 0 || guest.SerializeState() == saved)
                    throw new InvalidOperationException("Delete failed");
                snapshots.Add(guest.SerializeState());
                guest.RestoreState(saved);
                if (guest.SerializeState() != saved) throw new InvalidOperationException("Undo delete failed");
            }
            else if (name == "WeatherForecastProjector")
                guest.ApplyEvent("WeatherForecastCreated", created, [], null);
            else if (name == "RoomProjector")
                guest.ApplyEvent("RoomCreated",
                    """{"roomId":"00000000-0000-0000-0000-000000000012","name":"A","capacity":8,"location":"Tokyo","equipment":[],"requiresApproval":false}""", [], null);
            else
                continue;

            var state = guest.SerializeState();
            if (state == initial) throw new InvalidOperationException($"No mutation for {name}");
            snapshots.Add(state);
            guest.RestoreState(initial);
            if (guest.SerializeState() != initial) throw new InvalidOperationException($"Reset failed for {name}");
            guest.RestoreState(state);
            if (guest.SerializeState() != state) throw new InvalidOperationException($"Restore failed for {name}");
        }
        Console.WriteLine(JsonSerializer.Serialize(snapshots));
    }
}
