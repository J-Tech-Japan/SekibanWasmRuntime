"""Offline check of a trusted G108 pair. Never reads or writes a live store."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import tempfile
import uuid

import run
import transitions

MODULES = ("csharp-weather-netwasm.wasm", "csharp-weather-rollback.wasm")
MAX_EVENTS = 1000


def require(ok, message):
    if not ok:
        raise ValueError(message)


def digest(data):
    return hashlib.sha256(data).hexdigest()


def verified_modules(pair, expected, work):
    manifest = json.loads((pair / "manifest.json").read_bytes())
    data = [(pair / name).read_bytes() for name in MODULES]
    require(digest(b"".join(data)) == expected, "Untrusted pair")
    paths = []
    for name, content, info in zip(MODULES, data, (manifest, manifest["rollback"])):
        require(info["module"] == name and info["sha256"] == digest(content)
                and info["wasmBytes"] == len(content), "Manifest mismatch")
        path = work / name
        path.write_bytes(content)
        paths.append(path)
    return paths


def fields(obj, names):
    require(type(obj) is dict and set(obj) == set(names.split()), "Invalid fields")


def unique(items):
    require(len(dict(items)) == len(items), "Duplicate JSON key")
    return dict(items)


def positive(value):
    return type(value) is int and 0 < value <= 2147483647


def history(raw, expected):
    require(digest(raw) == expected, "History digest mismatch")
    doc = json.loads(raw.decode("utf8"), object_pairs_hook=unique)
    fields(doc, "count through events")
    rows = doc["events"]
    require(type(rows) is list and positive(doc["count"]) and
            doc["count"] == len(rows) <= MAX_EVENTS, "Invalid count")
    groups = {}
    last = 0
    for seq, row in enumerate(rows, 1):
        fields(row, "sequence position type payload")
        position = row["position"]
        require(positive(row["sequence"]) and row["sequence"] == seq
                and type(position) is int and last < position <= 2**63 - 1, "Out of order")
        last = position
        kind, payload = row["type"], row["payload"]
        require(kind in ("EquipmentTypeCreated", "EquipmentTypeUpdated"), "Unsupported event")
        create = kind == "EquipmentTypeCreated"
        fields(payload, "equipmentTypeId name description maxPerReservation" +
               (" totalQuantity" if create else ""))
        key = payload["equipmentTypeId"]
        require(isinstance(key, str) and str(uuid.UUID(key)) == key and uuid.UUID(key).int, "Invalid ID")
        require(create == (key not in groups), "Missing or duplicate create")
        require(all(isinstance(payload[k], str) and len(payload[k].encode()) <= 1024
                    for k in ("name", "description")) and payload["name"].strip(), "Invalid text")
        group = groups.setdefault(key, {"events": [], "states": [{}]})
        state = {**group["states"][-1], **payload}
        require(positive(state["totalQuantity"]) and positive(state["maxPerReservation"])
                and state["maxPerReservation"] <= state["totalQuantity"], "Invalid quantities")
        group["events"].append({"type": kind, "payload": payload})
        group["states"].append(state)
        group["position"] = last
    require(type(doc["through"]) is int and last == doc["through"], "Wrong checkpoint")
    return groups


def replay(paths, cases):
    request = json.dumps(cases, ensure_ascii=False).encode()
    results = []
    for path in paths:
        result = subprocess.check_output(["dotnet", run.runner(True), path, "--replay"],
                                         input=request, timeout=180)
        states = json.loads(result)
        require(len(states) == len(cases) and all(len(s) == len(c["events"]) + 1
                for s, c in zip(states, cases)), "Missing states")
        results.append(states)
    require(results[0] == results[1], "Rollback diverged")
    return results[0]


def check(paths):
    cases = transitions.streams()
    states = replay(paths, cases)
    changed = set()
    variants = set()
    total = mutations = 0
    for case, series in zip(cases, states):
        for raw in series:
            state = json.loads(raw)
            if "$type" in state:
                variants.add(state["$type"])
        for event, before, after in zip(case["events"], series, series[1:]):
            kind = event["type"]
            total += 1
            require((before == after) == (kind in transitions.UNCHANGED), f"Unexpected effect for {kind}")
            if before != after:
                changed.add(kind)
                mutations += 1
    require(len(variants) == 17, "Missing polymorphic states")
    # Pin the full wire transcript, including intermediate values and discriminators.
    fingerprint = digest(json.dumps(states).encode())
    require(fingerprint == "69479b39828d8ef69b1afa2adfdf8e32c0e04b4681e710d9d5c14c3a4f920e69", "Review changed wire transcript")
    return dict(streams=len(cases), projectors=len({c["projector"] for c in cases}),
                steps=total, mutations=mutations, changedTypes=sorted(changed),
                unchangedTypes=sorted(transitions.UNCHANGED), variants=sorted(variants), transcript=fingerprint)


def rebuild(paths, groups):
    cases = [dict(projector="EquipmentTypeProjector", events=g["events"]) for g in groups.values()]
    states = replay(paths, cases)
    snapshots = []
    for (key, group), series in zip(groups.items(), states):
        for raw, expected in zip(series, group["states"]):
            actual = json.loads(raw, object_pairs_hook=unique)
            require(json.dumps(actual, sort_keys=True) == json.dumps(expected, sort_keys=True),
                    "Unexpected equipment state")
        snapshots.append(dict(id=key, eventCount=len(group["events"]), position=group["position"],
                              stateJson=series[-1]))
    return snapshots


def save(output, report):
    with tempfile.NamedTemporaryFile(dir=output.parent) as file:
        file.write(json.dumps(report, indent=2).encode() + b"\n")
        file.flush()
        os.link(file.name, output)  # Atomic creation, including refusal of existing symlinks.


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--pair", type=Path, required=True)
    parser.add_argument("--pair-sha256", required=True)
    parser.add_argument("--history", type=Path)
    parser.add_argument("--history-sha256")
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    groups = None
    if any(v is not None for v in (args.history, args.history_sha256, args.output)):
        if not (args.history and args.history_sha256 and args.output):
            parser.error("History, digest and output must be supplied together")
        with args.history.open("rb") as file:
            raw = file.read(8388609)
        require(len(raw) <= 8388608, "Export exceeds 8 MiB")
        groups = history(raw, args.history_sha256)
    with tempfile.TemporaryDirectory() as directory:
        paths = verified_modules(args.pair, args.pair_sha256, Path(directory))
        run.build_runner(True)
        report = dict(pairSha256=args.pair_sha256, coverage=check(paths))
        if groups:
            snapshots = rebuild(paths, groups)
            report.update(historySha256=args.history_sha256, count=sum(x["eventCount"] for x in snapshots),
                          through=max(x["position"] for x in snapshots))
            save(args.output, dict(report, snapshots=snapshots))
        print(json.dumps(report))


if __name__ == "__main__":
    main()
