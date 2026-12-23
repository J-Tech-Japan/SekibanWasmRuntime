using Sekiban.Dcb.Actors;

namespace Sekiban.Dcb.WasmRuntime.Host;

internal static class RuntimeHostFallbackInterval
{
    internal static int Resolve(IConfiguration configuration)
    {
        var candidate = configuration["Sekiban:MultiProjection:FallbackCheckIntervalSeconds"]
            ?? configuration["SEKIBAN_WASM_MULTIPROJECTION_FALLBACK_CHECK_INTERVAL_SECONDS"];
        // Zero disables checks. DCB applies the timer ceiling and initial jitter.
        return int.TryParse(candidate, out var seconds) && seconds >= 0
            ? seconds
            : new GeneralMultiProjectionActorOptions().FallbackCheckIntervalSeconds;
    }
}
