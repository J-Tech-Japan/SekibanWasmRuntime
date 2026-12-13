import json
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

import candidate
import run


class CandidateTests(unittest.TestCase):
    def test_changed_reference(self):
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / "module.wasm"
            path.write_bytes(b"unreviewed")
            with self.assertRaisesRegex(ValueError, "pinned"):
                candidate.check_reference(path)

    def test_only_distinct_components_as_reader(self):
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / "reader.wasm"
            path.write_bytes(bytes.fromhex("0061736d01000000"))
            with self.assertRaises(ValueError):
                candidate.reader_bytes(path)
            path.write_bytes(bytes.fromhex("0061736d0d000100"))
            with patch.object(candidate, "REFERENCE", candidate.digest(path.read_bytes())):
                with self.assertRaises(ValueError):
                    candidate.reader_bytes(path)

    def test_paired_mode_requires_only_the_known_legacy_failure(self):
        with patch.object(candidate, "check_rollback") as rollback:
            with self.assertRaisesRegex(ValueError, "behavior changed"):
                candidate.confirm_legacy_limit("legacy", {}, {})
            rollback.side_effect = candidate.RestoreMismatch(["RoomProjector", "EquipmentTypeProjector"])
            with self.assertRaises(candidate.RestoreMismatch):
                candidate.confirm_legacy_limit("legacy", {}, {})
            rollback.side_effect = candidate.RestoreMismatch(["EquipmentTypeProjector"])
            self.assertEqual(["EquipmentTypeProjector"], candidate.confirm_legacy_limit("legacy", {}, {}))

    def test_reader_cannot_differ_on_equipment(self):
        with patch("candidate.subprocess.check_output", return_value=b'{"EquipmentTypeProjector":"{}"}'):
            with self.assertRaisesRegex(ValueError, "Different rollback"):
                candidate.validate_reader("reader", "module", {}, {"EquipmentTypeProjector": "active"}, {})

    def test_replay_limits(self):
        def row():
            return {"samples": [{"hash": str(i), "linearBytes": 1024} for i in range(candidate.ROUNDS + 1)]}

        baseline = row()
        candidate.check_replay(baseline, row())
        changed = row()
        changed["samples"][1]["hash"] = "different"
        with self.assertRaisesRegex(ValueError, "Replay"):
            candidate.check_replay(baseline, changed)
        truncated = row()
        truncated["samples"].pop()
        with self.assertRaisesRegex(ValueError, "Replay"):
            candidate.check_replay(truncated, truncated)
        large = row()
        large["samples"][2]["linearBytes"] = 33 * 2**20
        with self.assertRaisesRegex(ValueError, "memory"):
            candidate.check_replay(baseline, large)

    def test_new_equipment_schema_does_not_hide_other_differences(self):
        with patch("run.subprocess.check_output", side_effect=[
            b'{"EquipmentTypeProjector":"{}", "count":"1"}',
            b'{"EquipmentTypeProjector":"active", "count":"2"}',
        ]):
            with self.assertRaisesRegex(ValueError, "count"):
                run.compare_contracts(["reference", "new"], True)

    def test_rollback_submits_active_equipment_and_rejects_empty_result(self):
        equipment = "EquipmentTypeProjector"
        baseline = {str(i): "{}" for i in range(21)}
        baseline[equipment] = "{}"
        active = dict(baseline)
        active[equipment] = '{"name":"Screen","totalQuantity":4}'
        with patch("candidate.subprocess.check_output", return_value=json.dumps(baseline)) as restore:
            with self.assertRaisesRegex(ValueError, equipment):
                candidate.check_rollback("legacy", baseline, active)
            self.assertEqual(active, json.loads(restore.call_args.kwargs["input"]))
        with patch("candidate.subprocess.check_output", return_value=json.dumps(active)):
            candidate.check_rollback("compatible", active, active)

    def test_incomplete_restore(self):
        with patch("candidate.subprocess.check_output", return_value=b'{}'):
            with self.assertRaisesRegex(ValueError, "eleven"):
                candidate.cross_restore("guest", {})


if __name__ == "__main__":
    unittest.main()
