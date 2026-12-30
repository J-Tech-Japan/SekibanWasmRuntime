using System.Diagnostics;
using System.Text.Json;
using Sekiban.Dcb.WasmRuntime.Wasmtime;
using Wasmtime;

const int count = 3000;
var events = Enumerable.Range(0, count).Select(i => (
    Type: i % 3 == 2 ? "Dispatched" : "Received",
    Body: $"{{\"quantity\":{i%17+1}}}",
    Delta: (i % 3 == 2 ? -1 : 1) * (i%17+1))).ToArray();
var expected = events.Sum(e => e.Delta);
var clock = Stopwatch.StartNew();
using var runtime = new WasmtimeRuntime();
using var module = new WasmtimeModuleCache(runtime).GetOrLoad(Path.GetFullPath(args[0]));
using var linker = runtime.CreateLinker();
using var store = new Store(runtime.Engine);
store.SetWasiConfiguration(new WasiConfiguration().WithInheritedStandardError());
using var guest = new WasmtimePrimitiveProjectionInstance(
    store, linker.Instantiate(store, module), "StockProjection");
double loadMs = clock.Elapsed.TotalMilliseconds;

void Check(int quantity)
{
    using var state = JsonDocument.Parse(guest.SerializeState());
    if (state.RootElement.GetProperty("quantity").GetInt32() != quantity)
        throw new Exception($"Expected {quantity}, got {state.RootElement}");
}

void Replay()
{
    foreach (var e in events) guest.ApplyEvent(e.Type, e.Body, [], null);
}

if (args[1] == "verify")
{
    Check(0);
    guest.ApplyEvent("Received", """{"quantity":10}""", [], null);
    Check(10);
    var snapshot = guest.SerializeState();
    using var other = new Store(runtime.Engine);
    other.SetWasiConfiguration(new WasiConfiguration().WithInheritedStandardError());
    using var restored = new WasmtimePrimitiveProjectionInstance(
        other, linker.Instantiate(other, module), "StockProjection");
    restored.RestoreState(snapshot);
    restored.ApplyEvent("Dispatched", """{"quantity":4}""", [], null);
    using var six = JsonDocument.Parse(restored.SerializeState());
    if (six.RootElement.GetProperty("quantity").GetInt32() != 6) throw new Exception("restore");
    foreach (int q in new[] { int.MinValue, -123, 0, 123, int.MaxValue })
    {
        guest.RestoreState($$"""{"quantity":{{q}}}""");
        Check(q);
    }
    guest.RestoreState("""{"quantity":0}""");
    int total = 0;
    foreach (var e in events)
    {
        guest.ApplyEvent(e.Type, e.Body, [], null);
        Check(total += e.Delta);
    }
    Console.WriteLine($"verified {args[0]}: {total}");
    return;
}

var rounds = int.Parse(args[1]);
Replay();
Check(expected);
long before = guest.GetLinearMemoryBytes();
double seconds = 0;
for (int i = 0; i < rounds; i++)
{
    clock.Restart();
    Replay();
    clock.Stop();
    seconds += clock.Elapsed.TotalSeconds;
    Check(expected * (i + 2));
}
using var proc = Process.GetCurrentProcess();
Console.WriteLine(JsonSerializer.Serialize(new {
    count, rounds, loadMs, seconds, eps = rounds * count / seconds,
    before, after = guest.GetLinearMemoryBytes(), rss = proc.WorkingSet64,
    quantity = expected * (rounds + 1)
}));
