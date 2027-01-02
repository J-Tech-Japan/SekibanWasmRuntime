using System.Text.Json.Nodes;
using Sekiban.Dcb.WasmRuntime.Wasmtime;

// Replay the compiled guest, including a second path restored at every event boundary.
if (args.Length != 2) throw new ArgumentException("Expected module.wasm and transitions.json");
var spec = JsonNode.Parse(File.ReadAllText(args[1]))!;
var projector = spec["projector"]!.GetValue<string>();
var options = new WasmtimeHostOptions
{
    DefaultModulePath = Path.GetFullPath(args[0]),
    MaxPooledInstancesPerProjector = 0
};
using var runtime = new WasmtimeRuntime(options);
using var host = new WasmtimePrimitiveProjectionHost(runtime, new WasmtimeModuleCache(runtime), options);

var count = 0;
var context = "initial";
try
{
    foreach (var scenario in spec["cases"]!.AsArray())
    {
        var id = scenario!["id"]!.GetValue<string>();
        using var live = host.CreateFreshInstance(projector);
        var before = live.SerializeState();
        var expected = spec["initial"]!.AsObject();
        context = $"{id}/0 initial";
        Check(expected, before);
        int index = 0;
        foreach (var transition in scenario["events"]!.AsArray())
        {
            var kind = transition!["kind"]!.GetValue<string>();
            var payload = transition["payload"]!.ToJsonString();
            context = $"{id}/{++index} {kind} restore";
            using var restored = host.CreateFreshInstance(projector);
            restored.RestoreState(before);
            Check(expected, restored.SerializeState());
            expected = transition["expected"]!.AsObject();
            context = $"{id}/{index} {kind} live";
            live.ApplyEvent(kind, payload, [], null);
            before = live.SerializeState();
            Check(expected, before);
            context = $"{id}/{index} {kind} resumed";
            restored.ApplyEvent(kind, payload, [], null);
            Check(expected, restored.SerializeState());
            count++;
        }
        if (index == 0) throw new InvalidDataException("Empty scenario");
    }
    if (count == 0) throw new InvalidDataException("No transitions");
    Console.WriteLine($"PASS {projector}: {count} transitions, live and restored");
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine($"PROJECTION_MISMATCH {context}: {e.Message}");
    return 1;
}

static void Check(JsonObject expected, string snapshot)
{
    var actual = JsonNode.Parse(snapshot)!.AsObject();
    // Compare just the fields observed by the model. An absent tag must serialize as {}.
    if (expected.Count == 0 && actual.Count != 0)
        throw new InvalidDataException($"expected empty state, got {snapshot}");
    foreach (var (key, value) in expected)
    {
        if (!actual.TryGetPropertyValue(key, out var observed) || !JsonNode.DeepEquals(value, observed))
            throw new InvalidDataException($"{key} expected {value}, got {observed?.ToJsonString() ?? "null or missing"}");
    }
}
