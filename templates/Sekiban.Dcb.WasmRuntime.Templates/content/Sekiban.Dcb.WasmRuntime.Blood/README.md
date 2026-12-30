# StockDemo

Replay stock events inside Wasmtime with a [Blood 0.0.26](https://github.com/anomalyco/blood/releases/tag/v0.0.26) guest.
Install the .NET 11 SDK, Python 3.9+, Bash, wasm-tools 1.244.0 and wasm-ld
(LLVM lld). Keep the Blood compiler beside its bundled standard library
and add its directory to PATH. On macOS or Linux run:

```bash
bash run.sh
```

The runner receives ten items, serializes a snapshot, restores it in a fresh
instance, dispatches four and checks for `{"quantity":6}`. No Docker or
database is needed. The guest is written to `artifacts/projection.wasm`.

Start with `blood/lib.blood`. Change a quantity in `Runner/Program.cs`
and update the expected value to try a different replay. Only trusted,
valid stock events with totals in the signed 32-bit range are supported.
An unknown event or malformed payload can trap.

The adapter in `blood/adapter.py` is specific to this example and compiler.
It allocates four bytes for the single i32 state and uses a 32-byte scratch
buffer for its JSON snapshot. Update the layout, initialization and snapshot
capacity together before extending the state. State lives until Store disposal.
