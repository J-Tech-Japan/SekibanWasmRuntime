using System.Text.Json;
using Sekiban.Dcb.WasmRuntime.Wasmtime;
using Wasmtime;

internal static class Contract
{
    private static (string Type, string Payload) Example(string name)
    {
        const string id = "00000000-0000-0000-0000-000000000012";
        const string user = "00000000-0000-0000-0000-000000000013";
        const string room = "00000000-0000-0000-0000-000000000014";
        const string start = "2026-01-02T12:00:00Z";
        const string end = "2026-01-02T13:00:00Z";
        (string, string) Input(string type, object payload) => (type, JsonSerializer.Serialize(payload));

        return name switch
        {
            "RoomProjector" => Input("RoomCreated", new
            {
                roomId = room, name = "会議室", capacity = 8, location = "Tokyo",
                equipment = new[] { "Screen" }, requiresApproval = false
            }),
            "ReservationProjector" or "UserMonthlyReservationProjector" =>
                Input("ReservationDraftCreated", new
                {
                    reservationId = id, roomId = room, organizerId = user, organizerName = "Ada",
                    startTime = start, endTime = end, purpose = "Planning"
                }),
            "RoomReservationsProjector" or "RoomDailyActivityProjector" =>
                Input("ReservationConfirmed", new
                {
                    reservationId = id, roomId = room, organizerId = user, startTime = start,
                    endTime = end, purpose = "Planning", confirmedAt = start
                }),
            "ApprovalRequestProjector" => Input("ApprovalFlowStarted", new
            {
                approvalRequestId = id, reservationId = id, roomId = room, requesterId = user,
                approverIds = new[] { "00000000-0000-0000-0000-000000000015" }, requestedAt = start
            }),
            "UserAccessProjector" => Input("UserAccessGranted",
                new { userId = user, initialRole = "Member", grantedAt = start }),
            "UserDirectoryProjector" => Input("UserRegistered",
                new { userId = user, displayName = "Ada", email = "ada@example.org", registeredAt = start }),
            "EquipmentTypeProjector" => Input("EquipmentTypeCreated",
                new { equipmentTypeId = id, name = "Screen", description = "HD", totalQuantity = 4, maxPerReservation = 2 }),
            _ => throw new ArgumentException(name)
        };
    }

    public static void Check(string file, bool restorePeer, bool legacy, string? profile = null)
    {
        using var runtime = new WasmtimeRuntime();
        using var module = new WasmtimeModuleCache(runtime).GetOrLoad(Path.GetFullPath(file));
        using var linker = runtime.CreateLinker();
        var snapshots = new Dictionary<string, string>();
        var peer = restorePeer
            ? JsonSerializer.Deserialize<Dictionary<string, string>>(Console.In.ReadToEnd())
                ?? throw new InvalidOperationException("Missing peer snapshots")
            : null;
        const string created = """{"forecastId":"a","location":"Tokyo","temperatureC":23,"summary":"sun","createdAt":"2026-01-01T00:00:00Z"}""";
        foreach (var name in new[] { "WeatherForecastProjection", "WeatherForecastProjector", "RoomProjector",
                     "ReservationProjector", "ApprovalRequestProjector", "RoomReservationsProjector",
                     "RoomDailyActivityProjector", "UserAccessProjector", "UserDirectoryProjector",
                     "UserMonthlyReservationProjector", "EquipmentTypeProjector" })
        {
            if (profile != null && name != "WeatherForecastProjection" &&
                !(profile == "--multi" && name == "WeatherForecastProjector")) continue;
            using var store = new Store(runtime.Engine);
            store.SetWasiConfiguration(new WasiConfiguration().WithInheritedStandardError());
            var instance = linker.Instantiate(store, module);
            using var guest = new WasmtimePrimitiveProjectionInstance(store, instance, name);
            var initial = guest.SerializeState();
            snapshots.Add(name + ".initial", initial);
            if (peer != null)
            {
                guest.RestoreState(peer[name]);
                snapshots.Add(name, guest.SerializeState());
                continue;
            }
            if (name == "WeatherForecastProjection")
            {
                // Call directly so a missing or failing export cannot fall back to single-event replay.
                var bytes = JsonSerializer.SerializeToUtf8Bytes(new[]
                {
                    new { eventType = "WeatherForecastCreated", payloadJson = created },
                    new { eventType = "WeatherForecastLocationUpdated", payloadJson =
                        """{"forecastId":"a","newLocation":"Osaka","updatedAt":"2026-01-02T00:00:00Z"}""" }
                });
                if (profile == "--host-batch")
                {
                    // Match WasmtimePrimitiveProjectionInstance's envelope, including its payload key.
                    bytes = JsonSerializer.SerializeToUtf8Bytes(new[]
                    {
                        new { eventType = "WeatherForecastCreated", eventPayloadJson = created },
                        new { eventType = "WeatherForecastLocationUpdated", eventPayloadJson =
                            """{"ForecastId":"a","NewLocation":"Osaka","UpdatedAt":"2026-01-02T00:00:00Z"}""" }
                    });
                }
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
                if (profile is "--batch" or "--host-batch")
                {
                    snapshots.Add(name, guest.SerializeState());
                    continue;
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
                snapshots.Add("count", count);
                snapshots.Add("list", list);
                var saved = guest.SerializeState();
                guest.ApplyEvent("WeatherForecastDeleted",
                    """{"forecastId":"a","deletedAt":"2026-01-03T00:00:00Z"}""", [], null);
                using var after = JsonDocument.Parse(guest.ExecuteQuery("GetWeatherForecastCountQuery", "{}"));
                if (after.RootElement.GetProperty("count").GetInt32() != 0 || guest.SerializeState() == saved)
                    throw new InvalidOperationException("Delete failed");
                snapshots.Add("deleted", guest.SerializeState());
                guest.RestoreState(saved);
                if (guest.SerializeState() != saved) throw new InvalidOperationException("Undo delete failed");
            }
            else if (name == "WeatherForecastProjector")
                guest.ApplyEvent("WeatherForecastCreated", created, [], null);
            else
            {
                var input = Example(name);
                guest.ApplyEvent(input.Type, input.Payload, [], null);
            }

            var state = guest.SerializeState();
            if (name == "EquipmentTypeProjector")
            {
                if (legacy && state == "{}")
                {
                    if (initial != "{}") throw new InvalidOperationException("Changed legacy equipment format");
                    snapshots.Add(name, state);
                    continue;
                }
                using var active = JsonDocument.Parse(state);
                if (active.RootElement.GetProperty("name").GetString() != "Screen" ||
                    active.RootElement.GetProperty("totalQuantity").GetInt32() != 4)
                    throw new InvalidOperationException("Lost equipment data");
            }
            if (state == initial) throw new InvalidOperationException($"No mutation for {name}");
            snapshots.Add(name, state);
            guest.RestoreState(initial);
            if (guest.SerializeState() != initial) throw new InvalidOperationException($"Reset failed for {name}");
            guest.RestoreState(state);
            if (guest.SerializeState() != state) throw new InvalidOperationException($"Restore failed for {name}");
            if (name == "EquipmentTypeProjector")
            {
                const string update = """
                    {"equipmentTypeId":"00000000-0000-0000-0000-000000000012","name":"Display","description":"HD","maxPerReservation":1}
                    """;
                guest.ApplyEvent("EquipmentTypeUpdated", update, [], null);
                var updated = guest.SerializeState();
                using var item = JsonDocument.Parse(updated);
                if (item.RootElement.GetProperty("name").GetString() != "Display" ||
                    item.RootElement.GetProperty("totalQuantity").GetInt32() != 4)
                    throw new InvalidOperationException("Equipment update after restore failed");

                // Legacy {} has no identity or quantity. Rebuild from the creation event.
                guest.RestoreState("{}");
                var input = Example(name);
                guest.ApplyEvent(input.Type, input.Payload, [], null);
                guest.ApplyEvent("EquipmentTypeUpdated", update, [], null);
                if (guest.SerializeState() != updated)
                    throw new InvalidOperationException("Equipment replay differs from restored state");
            }
        }
        Console.WriteLine(JsonSerializer.Serialize(snapshots));
    }
}
