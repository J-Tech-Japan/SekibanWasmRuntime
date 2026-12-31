"""Local NuGet installation and Wasmtime smoke test. Execute as a script."""
import hashlib
import json
import os
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile
from zipfile import ZipFile

import run

PACKAGE = "Sekiban.Dcb.WasmRuntime.NetWasm.Tool"
VERSION = "0.1.0-preview.2"


def smoke(root):
    feed = root / "feed"
    subprocess.run(["dotnet", "pack", "Generator", "-c", "Release", "-o", feed], cwd=run.ROOT, check=True)
    package = feed / f"{PACKAGE}.{VERSION}.nupkg"
    with ZipFile(package) as archive:
        names = archive.namelist()
        if (len(names) != len(set(names)) or "LICENSE" not in names or
                any("netwasm.sdk" in n.lower() for n in names)):
            raise ValueError("Unexpected tool package layout")
        # The SDK's ReadyToRun Roslyn works on the build machine but fails
        # across architectures. Portable AnyCPU Roslyn uses an I386 PE header.
        for assembly in ("Microsoft.CodeAnalysis", "Microsoft.CodeAnalysis.CSharp"):
            data = archive.read(f"tools/net11.0/any/{assembly}.dll")
            pe = struct.unpack_from("<I", data, 0x3c)[0]
            if struct.unpack_from("<H", data, pe + 4)[0] != 0x14c:
                raise ValueError(f"Architecture-specific Roslyn in tool package: {assembly}")

    settings = root / "feed.config"
    settings.write_text('<configuration><packageSources><clear/><add key="local" value="feed"/>'
                        '</packageSources></configuration>')
    tools = root / "tools"
    subprocess.run(["dotnet", "tool", "install", PACKAGE, "--version", VERSION, "--tool-path", tools,
                    "--configfile", settings], cwd=root, env=dict(os.environ, NUGET_PACKAGES=str(root / "cache")),
                   check=True)
    tool = tools / ("sekiban-netwasm.exe" if os.name == "nt" else "sekiban-netwasm")
    config = root / "Stock sample/domain.json"
    shutil.copytree(run.ROOT / "Profiles/Stock", config.parent)
    for profile, options in [
        ("projection", ["--compiler"]),
        ("projection", ["--compiler", "invalid"]),
        ("projection", ["--compiler", "dotnet", "--compiler", "netwasm"]),
        ("query", ["--compiler", "csharpc"]),
        ("batch", ["--compiler", "dotnet"]),
    ]:
        rejected = root / "Rejected"
        result = subprocess.run([tool, config, profile, rejected, *options], cwd=root,
                                capture_output=True, text=True)
        if not result.returncode or rejected.exists() or "netwasm" not in result.stderr:
            raise ValueError((profile, options, result.stderr))
    for compiler in ("dotnet", "csharpc"):
        output = root / compiler
        subprocess.run([tool, config, "projection", output, "--compiler", compiler], cwd=root, check=True)
        if (output / "Reactor.props").exists() != (compiler == "dotnet"):
            raise ValueError(compiler)
        if 'UnmanagedCallersOnly(EntryPoint = "apply_event")' not in (output / "Replay.g.cs").read_text():
            raise ValueError("Missing projection export")
    project = root / "Stock guest"
    cmd = [tool, config, "projection", project, "--build"]
    subprocess.run(cmd, cwd=root, check=True)
    module = project / "projection.wasm"
    data = module.read_bytes()
    # Keep the standalone WIT adapter byte-equivalent to the benchmark adapter.
    comparison = root / "original.wasm"
    run.adapt(project / "publish/Generated.wasm", comparison)
    if subprocess.check_output(["wasm-tools", "strip", "--all", comparison]) != data:
        raise ValueError("Standalone and benchmark adapters disagree")
    if subprocess.run(cmd, cwd=root, capture_output=True).returncode == 0 or data != module.read_bytes():
        raise ValueError("Existing output was not protected")
    if str(run.ROOT) in (project / "Generated.csproj").read_text(encoding="utf-8-sig"):
        raise ValueError("Generated project depends on the checkout")

    run.build_runner(True)
    events = [{"type": kind, "payload": {"quantity": n}}
              for kind, n in [("Received", 10), ("Dispatched", 4), ("Received", 1)]]
    streams = [{"projector": "StockProjection", "events": events}]
    result = subprocess.check_output(["dotnet", run.runner(True), module, "--replay"], cwd=root,
                                     input=json.dumps(streams).encode(), timeout=180)
    states = [json.loads(s) for s in json.loads(result)[0]]
    if states != [{"quantity": n} for n in [0, 10, 6, 7]]:
        raise ValueError(states)
    if destination := os.environ.get("TESTED_TOOL_DIR"):
        Path(destination).mkdir(parents=True, exist_ok=True)
        shutil.copyfile(package, Path(destination) / package.name)
    print(json.dumps(dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest(), states=states)))


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as tmp:
        smoke(Path(tmp))
