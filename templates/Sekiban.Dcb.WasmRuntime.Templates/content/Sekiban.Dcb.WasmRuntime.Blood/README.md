# StockDemo

Replay stock events inside Wasmtime with a [Blood 0.0.30](https://github.com/anomalyco/blood/releases/tag/v0.0.30) guest.
Install the .NET 11 SDK (11.0.101 or later in the 11.0 line), Python 3.9+, Bash, wasm-tools 1.264.0 and wasm-ld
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

## Optional Lean verification

With [elan](https://lean-lang.org/install/) installed, run `bash formal/verify.sh`
from this directory. This checks the model, rebuilds the Wasm and compares live
and restored projections. See [formal/README.md](formal/README.md).
The model proves that equal receipt and dispatch cancel, dispatch within
stock leaves a nonnegative total, and replay splits at any checkpoint.
It uses mathematical integers. All 13 replay steps stay within signed i32.
Negative totals are possible because these are events, not commands.
