"""Run a relocated stock publish on loopback, without cloud or a database server."""
import base64
import json
import os
from pathlib import Path
import shutil
import socket
import sqlite3
import subprocess
import sys
import tempfile
import time
from urllib.error import URLError
from urllib.request import Request, urlopen


def check(folder, args, initial, saved_id):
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
    # Do not write the test commit to a configured external SQLite file.
    env = {key: value for key, value in env.items()
           if not key.lower().startswith(("connectionstrings", "sekiban:", "sekiban__"))}
    env["SEKIBAN_SERVICE_ID"] = "stock-smoke"
    env.pop("WASMTIME_PREVIEW2_SHIM_PATH", None)
    with subprocess.Popen([folder / "run.sh", *args], cwd=folder.parent, env=env) as child:
        try:
            for _ in range(120):
                if child.poll() is not None:
                    raise RuntimeError("Runtime stopped during startup")
                try:
                    request("/ready")
                    break
                except URLError:
                    time.sleep(.25)
            else:
                raise RuntimeError("Runtime did not start")

            # Exercise the durable store separately from the transient instance API.
            tag = "Stock:12345678-1234-1234-1234-123456789012"
            base = "/api/sekiban/serialized/"
            if saved_id is None:
                payload = base64.b64encode(b'{"quantity":10}').decode()
                request(base + "commit", {"version": 1, "consistencyTags": [], "eventCandidates": [
                    {"eventPayloadName": "Received", "payload": payload, "tags": [tag]}]})
            latest = request(base + "tag-latest-sortable", {"tag": tag})
            position = latest["lastSortableUniqueId"]
            if not latest["exists"] or not position or (saved_id is not None and position != saved_id):
                raise ValueError(latest)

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
            return position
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
    initial = int(sys.argv[2]) if len(sys.argv) > 2 else 0
    saved = check(target, [], initial, None)
    db = sqlite3.connect(target / "events.db")
    try:
        rows = db.execute("SELECT EventType, SortableUniqueId FROM dcb_events").fetchall()
        if rows != [("Received", saved)]:
            raise ValueError(rows)
    finally:
        db.close()
    check(target, ["--low-memory"], initial, saved)
