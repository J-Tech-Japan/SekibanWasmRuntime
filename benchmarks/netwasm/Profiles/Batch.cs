using System.Text.Json;

namespace Probe;

public static partial class ReplayExports
{
    public static partial int ApplyEventsBatch(int id, int ptr, int size)
    {
        Check(id);
        using var doc = JsonDocument.Parse(Read(ptr, size));
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return -1;
        var count = 0;
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !(item.TryGetProperty("eventType", out var kind) || item.TryGetProperty("EventType", out kind)) ||
                kind.ValueKind != JsonValueKind.String ||
                !(item.TryGetProperty("eventPayloadJson", out var body) ||
                  item.TryGetProperty("EventPayloadJson", out body) ||
                  item.TryGetProperty("payloadJson", out body) ||
                  item.TryGetProperty("PayloadJson", out body)) || body.ValueKind != JsonValueKind.String)
                break;
            Apply(kind.GetString()!, body.GetString()!);
            count++;
        }
        return count;
    }
}
