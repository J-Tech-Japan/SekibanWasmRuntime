namespace SekibanDcbDecider.Wasm;

public static partial class ReplayExports
{
    public static partial int Alloc(int size) => WasmExports.Alloc(size);
    public static partial void Dealloc(int ptr, int size) => WasmExports.Dealloc(ptr, size);
    public static partial int CreateInstance(int ptr, int size) => WasmExports.CreateInstance(ptr, size);
    public static partial void ApplyEvent(int id, int k, int kl, int v, int vl) => WasmExports.ApplyEvent(id, k, kl, v, vl);
    public static partial int ApplyEventsBatch(int id, int ptr, int size) => WasmExports.ApplyEventsBatch(id, ptr, size);
    public static partial long ExecuteQuery(int id, int k, int kl, int v, int vl) => WasmExports.ExecuteQuery(id, k, kl, v, vl);
    public static partial long ExecuteListQuery(int id, int k, int kl, int v, int vl) => WasmExports.ExecuteListQuery(id, k, kl, v, vl);
    public static partial long SerializeState(int id) => WasmExports.SerializeState(id);
    public static partial void RestoreState(int id, int ptr, int size) => WasmExports.RestoreState(id, ptr, size);
    public static partial long MvMetadata() => WasmExports.MvMetadata();
    public static partial long MvInitialize(int a, int b, int c, int d, int e) => WasmExports.MvInitialize(a, b, c, d, e);
    public static partial long MvApplyEvent(int a, int b, int c, int d, int e, int f, int g) => WasmExports.MvApplyEvent(a, b, c, d, e, f, g);
}
