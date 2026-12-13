"""Exercise trusted local weather profiles against a trusted full guest."""
import copy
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
    pascal = copy.deepcopy(cases)
    for case in pascal:
        case["pascalWeather"] = True
        for event in case["events"]:
            event["payload"] = {k[0].upper() + k[1:]: v for k, v in event["payload"].items()}
    for index, name in enumerate(generate.PROFILES):
        module = directory / (name + ".wasm")
        wat = subprocess.check_output(["wasm-tools", "print", module], text=True)
        exports = set(re.findall(r'\(export "([^"]+)"', wat))
        for key, enabled in (("apply_events_batch", index >= 1), ("execute_query", index >= 2),
                             ("execute_list_query", index >= 2)):
            if (key in exports) != enabled:
                raise ValueError(f"{name} unexpected {key} availability")
        limit = 2 if index == 3 else 1
        states = rehearse.replay([reference, module], cases[:limit])
        # G108's payload binder traps on PascalCase input. Compare the generated
        # module against the full guest's canonical camelCase transcript instead.
        alternate = subprocess.check_output(["dotnet", run.runner(True), module, "--replay"],
                                            input=json.dumps(pascal[:limit]).encode(), timeout=180)
        if states != json.loads(alternate):
            raise ValueError("Property casing changed the projection")
        for seq in states:
            if len(seq) != 4 or len(set(seq)) != 4:
                raise ValueError("Expected create, update and delete effects")
        if index:
            # Direct batch call, no host fallback. Query checks include a filter and soft deletion.
            def check(path, mode):
                return json.loads(subprocess.check_output(["dotnet", run.runner(True), path, "--" + mode]))
            if check(module, "host-batch") != check(reference, "batch"):
                raise ValueError(f"{name} host envelope differs from reference")
            if check(module, name) != check(reference, name):
                raise ValueError(f"{name} differs from reference")
        print(name, module.stat().st_size, rehearse.digest(module.read_bytes()))


if __name__ == "__main__":
    verify(Path(sys.argv[1]), Path(sys.argv[2]))
