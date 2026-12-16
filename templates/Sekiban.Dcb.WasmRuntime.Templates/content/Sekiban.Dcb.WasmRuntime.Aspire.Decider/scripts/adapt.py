from pathlib import Path
import re
import subprocess
import sys


def adapt(module, output):
    """Wrap the pinned SDK's scalar WIT functions and invoke each post-return."""
    wat = subprocess.check_output(["wasm-tools", "print", module], text=True).rstrip()
    funcs = dict(re.findall(r'\(export "cm32p2\|\|([^"]+)" \(func (\d+)\)\)', wat))
    if not wat.endswith(")") or '"cm32p2_memory"' not in wat or '"cm32p2_initialize"' not in wat:
        raise ValueError("Unexpected NetWasm module layout")
    wat = wat[:-1].replace('(export "cm32p2_memory"', '(export "memory"')
    wat = wat.replace('(export "cm32p2_initialize"', '(export "_initialize"')
    # NetWasm trims unused imports. Custom MV projectors may call the query port.
    wat = wat.replace('(import "cm32p2|sekiban:decider/host@1" "mv-host-query-rows"',
                      '(import "env" "mv_host_query_rows"')
    exports = [
        ("alloc", 1, "i32"), ("dealloc", 2, ""), ("create-instance", 2, "i32"),
        ("apply-event", 5, ""), ("serialize-state", 1, "i64"), ("restore-state", 3, ""),
        ("apply-events-batch", 3, "i32"), ("execute-query", 5, "i64"),
        ("execute-list-query", 5, "i64"), ("mv-metadata", 0, "i64"),
        ("mv-initialize", 5, "i64"), ("mv-apply-event", 7, "i64"),
    ]
    for name, argc, result in exports:
        if name not in funcs or name + "_post" not in funcs:
            raise ValueError(f"Missing NetWasm export or post-return for {name}")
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
    raw = Path(output).with_suffix(".raw.wasm")
    subprocess.run(["wasm-tools", "parse", "-o", raw], text=True, input=wat + ")", check=True)
    subprocess.run(["wasm-tools", "strip", "--all", raw, "-o", output], check=True)
    subprocess.run(["wasm-tools", "validate", output], check=True)


if __name__ == "__main__":
    adapt(*sys.argv[1:])
