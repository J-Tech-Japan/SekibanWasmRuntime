"""Generate disposable NetWasm profiles. Run from benchmarks/netwasm."""
import argparse
import json
from pathlib import Path
import subprocess
import tempfile

import run

PROFILES = ("projection", "batch", "query", "multi")
CONFIG = run.ROOT / "Profiles/weather.json"
GENERATOR = run.ROOT / "Generator/bin/Release/net10.0/Generator.dll"


def build(profile, directory, config=CONFIG):
    project = directory / profile
    subprocess.run(["dotnet", GENERATOR, config, profile, project], check=True)
    output = directory / (profile + "-out")
    subprocess.run(["dotnet", "publish", project, "-c", "Release", "-o", output],
                   cwd=run.ROOT / "net11", check=True)
    assets = json.loads((project / "obj/project.assets.json").read_bytes())
    if any(p.lower().startswith("microsoft.codeanalysis") for p in assets["libraries"]):
        raise ValueError("Roslyn dependency in guest")
    adapted = output / "adapted.wasm"
    run.adapt(output / "Generated.wasm", adapted, full=profile in ("query", "multi"),
              batch=profile == "batch")
    module = directory / (profile + ".wasm")
    subprocess.run(["wasm-tools", "strip", "--all", adapted, "-o", module], check=True)
    subprocess.run(["wasm-tools", "validate", module], check=True)
    return module


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--config", type=Path, default=CONFIG)
    parser.add_argument("--profile", choices=PROFILES)
    args = parser.parse_args()
    subprocess.run(["dotnet", "build", "Generator", "-c", "Release"], cwd=run.ROOT, check=True)
    run.OUT.mkdir(exist_ok=True)
    directory = Path(tempfile.mkdtemp(prefix="profiles-", dir=run.OUT))
    for profile in ([args.profile] if args.profile else PROFILES):
        build(profile, directory, args.config.resolve())
    print(directory)


if __name__ == "__main__":
    main()
