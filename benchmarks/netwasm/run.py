"""Run from this directory with Python 3.9+ on Linux or macOS."""
import argparse
import gzip
import hashlib
import json
import os
from pathlib import Path
import re
from statistics import median
import subprocess
import sys

ROOT = Path(__file__).resolve().parent
OUT = ROOT / "artifacts"
RUNNER = ROOT / "Runner/bin/Release/net10.0/Runner.dll"
BASE = ROOT / "../../src/internalUsages/cs/modules/csharp-weather.wasm"


def adapt(module, output, full=False):
    """Wrap the pinned SDK's scalar WIT functions and invoke each post-return."""
    wat = subprocess.check_output(["wasm-tools", "print", module], text=True).rstrip()
    funcs = dict(re.findall(r'\(export "cm32p2\|\|([^"]+)" \(func (\d+)\)\)', wat))
    if not wat.endswith(")") or '"cm32p2_memory"' not in wat or '"cm32p2_initialize"' not in wat:
        raise ValueError("Unexpected NetWasm module layout")
    wat = wat[:-1].replace('(export "cm32p2_memory"', '(export "memory"')
    wat = wat.replace('(export "cm32p2_initialize"', '(export "_initialize"')
    exports = [
        ("alloc", 1, "i32"), ("dealloc", 2, ""), ("create-instance", 2, "i32"),
        ("apply-event", 5, ""), ("serialize-state", 1, "i64"), ("restore-state", 3, "")
    ]
    if full:
        exports.extend([("apply-events-batch", 3, "i32"), ("execute-query", 5, "i64"),
                        ("execute-list-query", 5, "i64")])
    for name, argc, result in exports:
        wat += f'(func (export "{name.replace("-", "_")}")' + " (param i32)" * argc
        if result:
            wat += f" (result {result}) (local {result})"
        wat += "".join(f" local.get {i}" for i in range(argc))
        wat += f" call {funcs[name]}"
        if result:
            wat += f" local.tee {argc}"
        wat += f" call {funcs[name + '_post']}"
        if result:
            wat += f" local.get {argc}"
        wat += ")\n"
    subprocess.run(["wasm-tools", "parse", "-o", output], text=True, input=wat + ")", check=True)
    subprocess.run(["wasm-tools", "validate", output], check=True)


def build(full):
    subprocess.run(["dotnet", "build", "Runner", "-c", "Release"], check=True)
    variants = {"current": BASE}
    if full:
        dest = OUT / "Full"
        subprocess.run(["dotnet", "publish", "Full", "-c", "Release", "-t:Rebuild",
                        "-p:NetWasmGarbageCollector=NetWasm", "-o", dest], check=True)
        variants["Full"] = dest / "projection.wasm"
        adapt(dest / "Full.wasm", variants["Full"], full=True)
        results = [json.loads(subprocess.check_output(["dotnet", RUNNER, module, "--check"]))
                   for module in variants.values()]
        if results[0] != results[1]:
            raise ValueError("Projection, batch or query mismatch")
        return variants
    for gc in ["Compact", "NetWasm", "NetWasmGen"]:
        dest = OUT / gc
        subprocess.run(["dotnet", "publish", "Guest", "-c", "Release", "-t:Rebuild",
                        "-p:NetWasmGarbageCollector=" + gc, "-o", dest], check=True)
        variants[gc] = dest / "weather.wasm"
        adapt(dest / "Guest.wasm", variants[gc])
    return variants


def measure(module, rounds):
    # wait4 supplies this child's high-water mark, independent of prior compiler runs.
    with (OUT / "runner.json").open("w+") as stream:
        with subprocess.Popen(["dotnet", RUNNER, module, str(rounds)], stdout=stream) as proc:
            _, status, usage = os.wait4(proc.pid, 0)
            proc.returncode = os.waitstatus_to_exitcode(status)
            if proc.returncode:
                raise RuntimeError(f"{module} exited with {proc.returncode}")
        stream.seek(0)
        row = json.load(stream)
    row["peakRssBytes"] = usage.ru_maxrss * (1 if sys.platform == "darwin" else 1024)
    return row


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--processes", type=int, default=5)
    parser.add_argument("--rounds", type=int, default=10)
    parser.add_argument("--full", action="store_true", help="Compare the internal guest using NetWasm GC")
    args = parser.parse_args()
    if min(args.processes, args.rounds) < 1 or sys.platform not in ("darwin", "linux"):
        parser.error("Use positive counts on Linux or macOS")
    os.chdir(ROOT)
    variants = build(args.full)
    names = list(variants)
    runs = {name: [] for name in names}
    reference = None
    for i in range(args.processes):
        for name in names:
            row = measure(variants[name], args.rounds)
            hashes = [s["hash"] for s in row["samples"]]
            if reference is None:
                reference = hashes
            if hashes != reference or len(hashes) != args.rounds + 1:
                raise ValueError(f"State mismatch in {name} process {i+1}")
            runs[name].append(row)
        names = names[1:] + names[:1]

    print("variant     warm ms/10240   final linear MiB   peak RSS MiB")
    for name, rows in runs.items():
        ms = median(s["ms"] for row in rows for s in row["samples"][1:])
        linear = median(row["samples"][-1]["linearBytes"] for row in rows)
        rss = median(row["peakRssBytes"] for row in rows)
        print(f"{name:12} {ms:12.2f} {linear/2**20:18.2f} {rss/2**20:14.2f}")
    digest, sizes = {}, {}
    print("variant       wasm bytes   gzip bytes")
    for name, path in variants.items():
        data = path.read_bytes()
        digest[name] = hashlib.sha256(data).hexdigest()
        compressed = len(gzip.compress(data, compresslevel=9, mtime=0))
        sizes[name] = {"wasmBytes": len(data), "gzipBytes": compressed}
        print(f"{name:12} {len(data):11} {compressed:12}")
    prefix = "full" if args.full else "results"
    report = OUT / f"{prefix}-{args.processes}x{args.rounds}.json"
    report.write_text(json.dumps({"sha256": digest, "sizes": sizes, "runs": runs}, indent=2) + "\n")
    print(report)


if __name__ == "__main__":
    main()
