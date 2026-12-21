namespace Sekiban.Dcb.WasmRuntime.Host;

public sealed class SekibanRuntimeMaterializedView
{
    /// <summary>
    ///     WASM module that exposes this materialized view. When omitted, the host falls back to
    ///     the manifest's default module path.
    /// </summary>
    public string? ModulePath { get; init; }

    public string ViewName { get; init; } = string.Empty;
    public int ViewVersion { get; init; } = 1;

    /// <summary>
    ///     Logical table names the projector declares. These are mirrored in the WASM module via
    ///     <c>IWasmMvProjector.LogicalTables</c> and are used by the host-side registry to compute
    ///     physical table names.
    /// </summary>
    public List<string> LogicalTables { get; init; } = [];

    /// <summary>
    ///     Full SHA-256 of the exact module bytes that the host is expected to instantiate. This
    ///     is intentionally separate from the internal Wasmtime cache key.
    /// </summary>
    public string? ModuleSha256 { get; init; }

    /// <summary>Versioned guest MV JSON ABI expected by the host.</summary>
    public string? AbiVersion { get; init; }

    /// <summary>Capabilities declared by the guest and deployment.</summary>
    public List<string> Capabilities { get; init; } = [];

    public SekibanRuntimeMaterializedView ResolvePath(string baseDirectory) =>
        new()
        {
            ModulePath = ModulePath is null
                ? null
                : Path.IsPathRooted(ModulePath)
                    ? ModulePath
                    : Path.GetFullPath(Path.Combine(baseDirectory, ModulePath)),
            ViewName = ViewName,
            ViewVersion = ViewVersion,
            LogicalTables = [.. LogicalTables],
            ModuleSha256 = ModuleSha256,
            AbiVersion = AbiVersion,
            Capabilities = [.. Capabilities]
        };
}
