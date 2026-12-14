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
                           Models=[], Owned=False, PayloadOnly=True)
        self.project("ev.Payload")

        self.event = "namespace Demo; public record Added(int Value) : IEventPayload;"
        (self.root / "Added.cs").write_text(self.event)

    def project(self, expression, helper=""):
        (self.root / "Totals.cs").write_text(
            "namespace Demo; public record Totals { "
            "public static object Project(Totals state, Event ev, List<ITag> tags, "
            "DcbDomainTypes domain, SortableUniqueId window) => " + expression + "; " + helper + " }")

    def generate(self, profile="projection", succeeds=True):
        config = self.root / "domain.json"
        config.write_text(json.dumps(self.config))
        dest = self.root / "guest"
        proc = subprocess.run(["dotnet", generate.GENERATOR, config, profile, dest],
                              cwd=self.root, capture_output=True, text=True)
        if not succeeds:
            self.assertNotEqual(proc.returncode, 0)
            return proc.stderr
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

    def test_payload_only_opt_in(self):
        for flag in [False, None]:
            if flag is None:
                del self.config["PayloadOnly"]
            else:
                self.config["PayloadOnly"] = flag
            self.assertIn("PayloadOnly", self.generate(succeeds=False))
            self.assertFalse((self.root / "guest").exists())

    def test_unsupported_context(self):
        for expr in ["ev.Metadata", "ev.Tags", "ev", "ev?.Payload", "ev.SortableUniqueId",
                     "tags.Count", "domain.GetType()", "window", "Unverified(ev)"]:
            with self.subTest(expr=expr):
                self.project(expr)
                self.generate(succeeds=False)
                self.assertFalse((self.root / "guest").exists())

    def test_forwarded_event(self):
        self.project("Next(ev)", "private static object Next(Event input) => input.Metadata;")
        self.assertIn("beyond Payload", self.generate(succeeds=False))
        self.project("Next(ev)", "private static object Next(Event input) => input.Payload;")
        self.assertIn("Totals.Project(", self.generate())

    def test_owned_entry(self):
        self.config["Owned"] = True
        self.project("state", "public void ApplyOwned(Event x) { var id = x.Id; }")
        self.assertIn("beyond Payload", self.generate(succeeds=False))

    def test_shadowed_forwarder(self):
        for local in ("Func<Event, object> Next = e => e.Metadata;",
                      "object Next(Event x) => x.Metadata;",
                      "var Next = (Event x) => x.Metadata;"):
            with self.subTest(local=local):
                (self.root / "Totals.cs").write_text(
                    "namespace Demo; public record Totals { "
                    "private static object Next(Event input) => input.Payload; "
                    "public static object Project(Totals state, Event ev, List<ITag> tags, "
                    "DcbDomainTypes domain, SortableUniqueId window) { " + local + " return Next(ev); } }")
                self.assertIn("beyond Payload", self.generate(succeeds=False))
                self.assertFalse((self.root / "guest").exists())
