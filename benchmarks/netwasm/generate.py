"""Generate disposable NetWasm profiles. Run from benchmarks/netwasm."""
import argparse
import shutil
from pathlib import Path
import subprocess
import tempfile

import run

PROFILES = ("projection", "batch", "query", "multi")
CONFIG = run.ROOT / "Profiles/weather.json"
GENERATOR = run.ROOT / "Generator/bin/Release/net11.0/Generator.dll"


def build(profile, directory, config=CONFIG):
    project = directory / profile
    subprocess.run(["dotnet", GENERATOR, config, profile, project, "--build"], check=True)
    module = directory / (profile + ".wasm")
    shutil.copyfile(project / "projection.wasm", module)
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
