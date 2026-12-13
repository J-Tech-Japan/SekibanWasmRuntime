import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import rehearse as r

EXAMPLE = Path(__file__).with_name("equipment-example.json").read_bytes()


class RehearsalTests(unittest.TestCase):
    def test_interleaving(self):
        groups = r.history(EXAMPLE, r.digest(EXAMPLE))
        self.assertEqual([21, 14], [g["position"] for g in groups.values()])
        expected = [[json.dumps(s) for s in g["states"]] for g in groups.values()]
        with patch.object(r, "replay", return_value=expected):
            self.assertEqual([2, 1], [s["eventCount"] for s in r.rebuild([], groups)])
            expected[0][1] = "{}"
            with self.assertRaises(ValueError):
                r.rebuild([], groups)

    def test_export_integrity(self):
        with self.assertRaises(ValueError):
            r.history(EXAMPLE, "0" * 64)
        duplicate = EXAMPLE.replace(b'"count":', b'"count": 3, "count":')
        with self.assertRaises(ValueError):
            r.history(duplicate, r.digest(duplicate))

    def test_invalid_even_with_matching_hash(self):
        for change in (
            lambda d, e: e.pop(),
            lambda d, e: d.update(through=20),
            lambda d, e: d.update(count=0, events=[]),
            lambda d, e: e[1].update(sequence=True),
            lambda d, e: e[1].update(sequence=3),
            lambda d, e: e[1].update(position=7),
            lambda d, e: e[1].update(type="EquipmentItemRegistered"),
            lambda d, e: e[1].update(payload=e[0]["payload"]),
            lambda d, e: e[2]["payload"].update(equipmentTypeId="00000000-0000-0000-0000-000000000007"),
            lambda d, e: e[0]["payload"].update(equipmentTypeId="x"),
            lambda d, e: e[0]["payload"].update(totalQuantity=True),
            lambda d, e: e[2]["payload"].update(maxPerReservation=5),
            lambda d, e: e[2]["payload"].pop("name"),
            lambda d, e: e[2]["payload"].update(totalQuantity=1),
        ):
            doc = json.loads(EXAMPLE)
            change(doc, doc["events"])
            raw = json.dumps(doc).encode()
            with self.subTest(doc=doc), self.assertRaises(ValueError):
                r.history(raw, r.digest(raw))

    def test_wrong_pair_and_manifest(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            for name in r.MODULES:
                (root / name).write_bytes(b"a")
            (root / "manifest.json").write_text(json.dumps(
                dict(module=r.MODULES[0], sha256=r.digest(b"b"), wasmBytes=1, rollback={})))
            for value in (b"ab", b"aa"):
                with self.assertRaises(ValueError):
                    r.verified_modules(root, r.digest(value), root)

    def test_peer_difference_and_missing_step(self):
        for result in (b'[["{}","x"]]', b'[["{}"]]'):
            with patch.object(r.subprocess, "check_output", side_effect=[b'[["{}","y"]]', result]):
                with self.assertRaises(ValueError):
                    r.replay(["a", "b"], [{"events": [{}]}])

    def test_no_overwrite(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "out"
            r.save(path, {"original": True})
            with self.assertRaises(FileExistsError):
                r.save(path, {})
            self.assertEqual({"original": True}, json.loads(path.read_bytes()))
