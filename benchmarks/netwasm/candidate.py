"""Build and validate the internal NetWasm guest without replacing the reference."""
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

import run

REFERENCE = "e41ce8a95c7c049301bfd464feede857471132d69fa66da3137439a5f631b7a3"
ROUNDS = 100
NAME = "csharp-weather-netwasm.wasm"


def digest(data):
    return hashlib.sha256(data).hexdigest()


def check_reference(path):
    if digest(path.read_bytes()) != REFERENCE:
        raise ValueError("Expected the pinned csharp-weather.wasm from a clean checkout")


def check_replay(baseline, candidate):
    def hashes(row):
        return [sample["hash"] for sample in row["samples"]]
    if len(hashes(baseline)) != ROUNDS + 1 or hashes(candidate) != hashes(baseline):
        raise ValueError("Replay differs from reference")
    if max(s["linearBytes"] for s in candidate["samples"]) > 32 * 2**20:
        raise ValueError("Guest exceeded the 32 MiB linear memory budget")


def cross_restore(module, snapshots):
    restored = json.loads(subprocess.check_output(
        ["dotnet", run.runner(True), module, "--restore-peer"], input=json.dumps(snapshots).encode()))
    expected = {k: v for k, v in snapshots.items() if k not in ("count", "list", "deleted")}
    if restored != expected or len(restored) != 22:
        raise ValueError("Expected eleven initial and eleven restored projector states")


def main():
    if sys.platform not in ("darwin", "linux"):
        raise SystemExit("Use macOS or Linux")
    check_reference(run.BASE)
    sdk = run.ROOT / "net11"
    project = ET.parse(run.ROOT / "Full/Full.csproj")
    manifest = {
        "module": NAME, "referenceSha256": REFERENCE,
        "guestSdk": project.getroot().attrib["Sdk"],
        "dotnetSdk": subprocess.check_output(["dotnet", "--version"], cwd=sdk, text=True).strip(),
        "wasmTools": subprocess.check_output(["wasm-tools", "--version"], text=True).strip(),
        "target": "net11.0-netwasm", "gc": "NetWasm", "ownedForecasts": True,
    }
    run.OUT.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=run.OUT) as temp:
        work = Path(temp)
        baseline = work / "reference.wasm"
        baseline.write_bytes(run.BASE.read_bytes())
        check_reference(baseline)
        run.build_runner(True)
        copy = run.publish_full("Copy11", work / "copy", True)
        module = run.publish_full("Owned11", work / "publish", True)
        data = module.read_bytes()
        if not data or len(data) > 5 * 2**20:
            raise ValueError("Expected a nonempty guest within 5 MiB")
        reference, copied, candidate = run.compare_contracts([baseline, copy, module], True)
        cross_restore(module, reference)
        cross_restore(copy, candidate)
        cross_restore(module, copied)
        # Rollback can restore only the legacy empty equipment snapshot.
        rollback = dict(candidate, EquipmentTypeProjector=reference["EquipmentTypeProjector"])
        cross_restore(baseline, rollback)
        rows = {name: run.measure(path, ROUNDS, True) for name, path in
                [("current", baseline), ("Owned11", module)]}
        check_replay(rows["current"], rows["Owned11"])
        check_reference(run.BASE)
        if module.read_bytes() != data:
            raise ValueError("Guest changed during validation")
        manifest.update(sha256=digest(data), wasmBytes=len(data), projectors=11,
                        copyOwnedBidirectional=11, legacyBidirectional=10,
                        releaseBlocked=["EquipmentTypeProjector requires migration or event replay"], timedUpdates=ROUNDS * 10240,
                        replay=rows)
        stage = work / "verified"
        stage.mkdir()
        (stage / NAME).write_bytes(data)
        (stage / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n")
        target = run.OUT / ("candidate-" + manifest["sha256"])
        if target.exists():
            raise FileExistsError(f"Preserving existing candidate at {target}")
        stage.rename(target)
        print(target)


if __name__ == "__main__":
    main()
