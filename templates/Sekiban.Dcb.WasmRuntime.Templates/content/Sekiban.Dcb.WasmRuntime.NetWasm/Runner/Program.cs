using System.Text.Json;
using Sekiban.Dcb.WasmRuntime.Wasmtime;

var options = new WasmtimeHostOptions
{
    DefaultModulePath = Path.GetFullPath(args.Single()),
    MaxPooledInstancesPerProjector = 0
};
using var runtime = new WasmtimeRuntime(options);
using var host = new WasmtimePrimitiveProjectionHost(runtime, new WasmtimeModuleCache(runtime), options);
using var stock = host.CreateInstance("StockProjection");
stock.ApplyEvent("Received", """{"quantity":10}""", [], null);
var snapshot = stock.SerializeState();

using var restored = host.CreateFreshInstance("StockProjection");
restored.RestoreState(snapshot);
restored.ApplyEvent("Dispatched", """{"quantity":4}""", [], null);
var result = restored.SerializeState();
Console.WriteLine(result);
using var state = JsonDocument.Parse(result);
if (state.RootElement.GetProperty("quantity").GetInt32() != 6)
    throw new InvalidOperationException("Expected six units after replay.");
