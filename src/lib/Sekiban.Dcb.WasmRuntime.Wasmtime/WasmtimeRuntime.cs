using global::Wasmtime;

namespace Sekiban.Dcb.WasmRuntime.Wasmtime;

public sealed class WasmtimeRuntime : IDisposable
{
    public Engine Engine { get; }
    public object SyncRoot { get; } = new();

    public WasmtimeRuntime() : this(new WasmtimeHostOptions())
    {
    }

    public WasmtimeRuntime(WasmtimeHostOptions options)
    {
        var config = new Config();
        if (options.StaticMemoryMaximumSizeBytes is { } staticMemoryMaximumSizeBytes &&
            staticMemoryMaximumSizeBytes > 0)
        {
            config.WithStaticMemoryMaximumSize(staticMemoryMaximumSizeBytes);
        }

        Engine = new Engine(config);
    }

    public Linker CreateLinker()
    {
        var linker = new Linker(Engine);
        DefineSekibanImports(linker);
        return linker;
    }

    /// <summary>Define WASI and the runtime adapters on a caller-owned linker.
    /// Configure the engine, store limits and epoch deadlines before instantiation.</summary>
    public static void DefineSekibanImports(Linker linker)
    {
        ArgumentNullException.ThrowIfNull(linker);
        linker.DefineWasi();
        // NetWasm 0.18 core modules request a fresh seed for randomized hashing.
        linker.DefineFunction("cm32p2|netwasm:runtime/random@1", "get-random-u64",
            static () => BitConverter.ToInt64(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8)));
        new Preview2Imports(linker).DefineWasiPreview2Stubs();
    }

    public void Dispose()
    {
        Engine.Dispose();
    }
}
