"""Benchmark one guest at a time in fresh .NET processes. Run build.sh first."""
import gzip
import hashlib
import json
import os
import platform
import random
import re
import subprocess
import sys
from pathlib import Path
from statistics import median

os.chdir(Path(__file__).resolve().parent)
os.environ.update(RAYON_NUM_THREADS="4", LC_ALL="C")
host = ["dotnet", "host/bin/Release/net11.0/Bench.dll"]
modules = {name: Path("out", name + ".wasm") for name in ("rust", "blood", "csharp", "go")}
darwin = sys.platform == "darwin"
time = ["/usr/bin/time", "-l" if darwin else "-v"]


def run(path, rounds):
    proc = subprocess.run(time + host + [path, str(rounds)], capture_output=True, text=True)
    if proc.returncode:
        raise RuntimeError(proc.stderr)
    row = json.loads(proc.stdout)
    if row["quantity"] != 8994 * (rounds + 1):
        raise ValueError(row)
    if darwin:
        row["peak"] = int(re.search(r"(\d+)\s+maximum resident set size", proc.stderr)[1])
    else:
        row["peak"] = int(re.search(r"Maximum resident set size \(kbytes\): (\d+)", proc.stderr)[1]) * 1024
    return row


data = {"system": platform.platform(), "modules": {}, "runs": []}
for name, path in modules.items():
    subprocess.run(host + [path, "verify"], check=True)
    blob = path.read_bytes()
    data["modules"][name] = dict(bytes=len(blob), gzip=len(gzip.compress(blob, mtime=0)),
                                 sha256=hashlib.sha256(blob).hexdigest())

rng = random.Random(122)
for rounds in (1, 100, 1000):
    for trial in range(9):
        order = list(modules)
        rng.shuffle(order)
        for name in order:
            row = run(modules[name], rounds)
            data["runs"].append(dict(name=name, trial=trial, **row))
    print(rounds * 3000, "events: name, eps, load ms, peak MiB, end RSS MiB, linear start/end MiB")
    for name in modules:
        rows = [r for r in data["runs"] if r["rounds"] == rounds and r["name"] == name]
        print(name, *[round(median(r[k] for r in rows) / scale, 3)
                      for k, scale in zip(("eps", "loadMs", "peak", "rss", "before", "after"),
                                          (1, 1, 2**20, 2**20, 2**20, 2**20))])
Path("out/results.json").write_text(json.dumps(data, indent=2) + "\n")
