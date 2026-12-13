using Sekiban.Dcb.WasmRuntime.Wasmtime;
using Wasmtime;
using Xunit;

namespace SekibanWasm.Cs.Tests;

public sealed class Preview2ImportsTests
{
    [Theory]
    [InlineData("0.2.0")]
    [InlineData("0.2.6")]
    public void ExtractedCoreCanCallClockAndAdapter(string version)
    {
        using var runtime = new WasmtimeRuntime();
        using var linker = runtime.CreateLinker();
        using var store = new Store(runtime.Engine);
        using var module = Module.FromText(runtime.Engine, "preview2", $"""
            (module
              (import "wasi:clocks/monotonic-clock@{version}" "now" (func $now (result i64)))
              (import "wasi_snapshot_preview1" "adapter_close_badfd" (func $close (param i32) (result i32)))
              (func (export "check") (result i32)
                (drop (call $now))
                (call $close (i32.const 42))))
            """);
        var instance = linker.Instantiate(store, module);
        Assert.Equal(8, instance.GetFunction<int>("check")!());
    }
}
