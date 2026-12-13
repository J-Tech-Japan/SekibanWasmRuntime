import json
from pathlib import Path
import subprocess
import tempfile
import unittest

import generate
import run


class GeneratorTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        subprocess.run(["dotnet", "build", "Generator", "-c", "Release"], cwd=run.ROOT, check=True)

    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.config = dict(Source=".", Namespace="Demo", Projection="Totals", Export="Totals",
                           Models=[], Owned=False)
        (self.root / "Totals.cs").write_text("namespace Demo; public record Totals;")
        self.event = "namespace Demo; public record Added(int Value) : IEventPayload;"
        (self.root / "Added.cs").write_text(self.event)

    def generate(self, profile="projection", succeeds=True):
        config = self.root / "domain.json"
        config.write_text(json.dumps(self.config))
        dest = self.root / "guest"
        proc = subprocess.run(["dotnet", generate.GENERATOR, config, profile, dest],
                              cwd=self.root, capture_output=True, text=True)
        if not succeeds:
            self.assertNotEqual(proc.returncode, 0)
            return
        self.assertEqual(proc.returncode, 0, proc.stderr)
        return (dest / "Replay.g.cs").read_text()

    def test_discovery_and_copy_default(self):
        del self.config["Owned"]
        (self.root / "Removed.cs").write_text(self.event.replace("Added", "Removed"))
        code = self.generate()
        self.assertIn("nameof(Added)", code)
        self.assertIn("nameof(Removed)", code)
        self.assertIn("Totals.Project(", code)
        self.assertNotIn("ApplyOwned", code)
        self.assertNotIn("Weather", code)
        self.generate(succeeds=False)

    def test_duplicate(self):
        (self.root / "More.cs").write_text(self.event)
        self.generate(succeeds=False)

    def test_unsupported_profile(self):
        self.generate("everything", succeeds=False)

    def test_empty(self):
        (self.root / "Added.cs").write_text("")
        self.generate(succeeds=False)

    def test_config_typo(self):
        self.config["OwnedTypo"] = True
        self.generate(succeeds=False)
