"""Exercise trusted local weather profiles against a trusted full guest."""
import json
from pathlib import Path
import re
import subprocess
import sys

import generate
import rehearse
import run
import transitions


def verify(directory, reference):
    run.build_runner(True)
    cases = [c for c in transitions.streams() if c["projector"].startswith("WeatherForecast")]
    cases.sort(key=lambda c: c["projector"] != "WeatherForecastProjection")
    if len(cases) != 2:
        raise ValueError("Review weather coverage")
    for index, name in enumerate(generate.PROFILES):
        module = directory / (name + ".wasm")
        wat = subprocess.check_output(["wasm-tools", "print", module], text=True)
        exports = set(re.findall(r'\(export "([^"]+)"', wat))
        for key, enabled in (("apply_events_batch", index >= 1), ("execute_query", index >= 2),
                             ("execute_list_query", index >= 2)):
            if (key in exports) != enabled:
                raise ValueError(f"{name} unexpected {key} availability")
        states = rehearse.replay([reference, module], cases[:2 if index == 3 else 1])
        for seq in states:
            if len(seq) != 4 or len(set(seq)) != 4:
                raise ValueError("Expected create, update and delete effects")
        if index:
            # Direct batch call, no host fallback. Query checks include a filter and soft deletion.
            def check(path):
                return json.loads(subprocess.check_output(["dotnet", run.runner(True), path, "--" + name]))
            if check(module) != check(reference):
                raise ValueError(f"{name} differs from reference")
        print(name, module.stat().st_size, rehearse.digest(module.read_bytes()))


if __name__ == "__main__":
    verify(Path(sys.argv[1]), Path(sys.argv[2]))
