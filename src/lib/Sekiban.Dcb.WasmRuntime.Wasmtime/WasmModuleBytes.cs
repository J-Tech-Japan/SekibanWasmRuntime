namespace Sekiban.Dcb.WasmRuntime.Wasmtime;

internal static class WasmModuleBytes
{
    // Match the preview2 shim: the largest embedded core module, last on ties.
    // This reads section framing only. Wasmtime validates the actual executable.
    internal static ReadOnlySpan<byte> EffectiveCore(ReadOnlySpan<byte> bytes)
    {
        if (WasmBinaryFormatDetector.IsCoreModule(bytes)) return bytes;
        ReadOnlySpan<byte> largest = FindCore(bytes, 0);
        if (largest.IsEmpty) throw new InvalidDataException("Component has no core module.");
        return largest;
    }

    private static ReadOnlySpan<byte> FindCore(ReadOnlySpan<byte> component, int depth)
    {
        if (depth >= 64 || !WasmBinaryFormatDetector.IsComponent(component))
            throw new InvalidDataException("Invalid or excessively nested WASM component.");

        ReadOnlySpan<byte> largest = default;
        var remaining = component[8..];
        while (!remaining.IsEmpty)
        {
            var section = remaining[0];
            var length = 0;
            var offset = 1;
            for (var shift = 0; ; shift += 7)
            {
                if (offset >= remaining.Length || shift > 28 ||
                    (shift == 28 && remaining[offset] > 7))
                    throw new InvalidDataException("Invalid component section length.");
                var b = remaining[offset++];
                length |= (b & 127) << shift;
                if (b < 128) break;
            }
            if (length > remaining.Length - offset)
                throw new InvalidDataException("Truncated component section.");
            var payload = remaining.Slice(offset, length);
            remaining = remaining[(offset + length)..];
            if (section == 4) payload = FindCore(payload, depth + 1);
            else if (section != 1) continue;
            else if (!WasmBinaryFormatDetector.IsCoreModule(payload))
                throw new InvalidDataException("Invalid core module header.");
            if (payload.Length >= largest.Length) largest = payload;
        }
        return largest;
    }
}
