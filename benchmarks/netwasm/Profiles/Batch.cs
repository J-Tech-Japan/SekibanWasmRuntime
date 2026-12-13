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
                !item.TryGetProperty("eventType", out var kind) || kind.ValueKind != JsonValueKind.String ||
                !item.TryGetProperty("payloadJson", out var body) || body.ValueKind != JsonValueKind.String)
                break;
            Apply(kind.GetString()!, body.GetString()!);
            count++;
        }
        return count;
    }
}
