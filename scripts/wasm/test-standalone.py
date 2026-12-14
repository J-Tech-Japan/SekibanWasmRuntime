"""Run a relocated stock publish on loopback, without cloud or a database server."""
import json
import os
from pathlib import Path
import shutil
import socket
import subprocess
import sys
import tempfile
import time
from urllib.error import URLError
from urllib.request import Request, urlopen


def check(folder, args, initial):
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        url = f"http://127.0.0.1:{sock.getsockname()[1]}"

    def request(path, body=None, method=None):
        data = json.dumps(body).encode() if body is not None else None
        req = Request(url + path, data, {"Content-Type": "application/json"}, method=method)
        with urlopen(req, timeout=10) as response:
            return json.loads(response.read() or b"null")

    env = dict(os.environ, ASPNETCORE_URLS=url, SEKIBAN_STORAGE_PROVIDER="sqlite",
               SEKIBAN_SQLITE_PATH=str(folder / "events.db"))
    env.pop("WASMTIME_PREVIEW2_SHIM_PATH", None)
    with subprocess.Popen([folder / "run.sh", *args], cwd=folder.parent, env=env) as child:
        try:
            for _ in range(120):
                if child.poll() is not None:
                    raise RuntimeError("Runtime stopped during startup")
                try:
                    request("/health")
                    break
                except URLError:
                    time.sleep(.25)
            else:
                raise RuntimeError("Runtime did not start")

            def create():
                data = request("/v1/instances", {"projectorName": "StockProjection"})
                return "/v1/instances/" + data["instanceId"]

            def check_initial(key):
                value = request(key + "/snapshot")
                if json.loads(value["stateJson"]) != {"quantity": initial}:
                    raise ValueError(value)

            instance = create()
            check_initial(instance)
            peer = create()
            for name, n, expected in [("Received", 10, 10), ("Dispatched", 4, 6), ("Received", 1, 7)]:
                request(instance + "/events", {"events": [
                    {"eventType": name, "payloadJson": json.dumps({"quantity": n}), "tags": []}]})
                snapshot = request(instance + "/snapshot")
                if json.loads(snapshot["stateJson"]) != {"quantity": initial + expected}:
                    raise ValueError(snapshot)
                request(instance, method="DELETE")
                instance = create()
                check_initial(instance)
                check_initial(peer)
                request(instance + "/snapshot", snapshot, "PUT")
                if request(instance + "/snapshot") != snapshot:
                    raise ValueError("Restore failed")
            request(instance, method="DELETE")
            request(peer, method="DELETE")
            print("Stock replay and restore passed", args, flush=True)
        finally:
            child.terminate()
            try:
                child.wait(15)
            except subprocess.TimeoutExpired:
                child.kill()
                child.wait()


with tempfile.TemporaryDirectory() as temp:
    target = Path(temp) / "relocated runtime"
    shutil.copytree(sys.argv[1], target)
    for flags in ([], ["--low-memory"]):
        check(target, flags, int(sys.argv[2]) if len(sys.argv) > 2 else 0)
