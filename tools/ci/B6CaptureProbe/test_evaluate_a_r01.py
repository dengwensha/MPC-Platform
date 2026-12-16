"""B6-02R01 synthetic end-to-end tests; no CAD or product acceptance."""
import json
import pathlib
import subprocess
import sys
import tempfile
import unittest

EVALUATOR = pathlib.Path(__file__).with_name("evaluate_a.py")
MIB = 1048576
R03 = "P01-R03-CurvedSurfaces.STEP"

class EvaluationTests(unittest.TestCase):
    def evaluate(self, increment, *, violations=False, full=False):
        with tempfile.TemporaryDirectory() as directory:
            root = pathlib.Path(directory)
            names = [R03] + ([f"control-{i}.step" for i in range(19)] if full else [])
            summary = dict(Trials=2, BeforeAfterTargetSemanticsRequired=True,
                           AllSemanticsAndInputIdentitiesVerified=True,
                           AllReleasedObjectsCollected=True, FileCount=len(names),
                           Rows=[dict(InputName=n) for n in names])
            (root / "Summary.json").write_text(json.dumps(summary))
            for trial in (1, 2):
                for label in ("baseline", "current"):
                    current = label == "current"
                    folder = root / f"trial-{trial}" / label / "capture"
                    folder.mkdir(parents=True)
                    for name in names:
                        warm = 14000000 if current and violations else 10000000
                        startup = 2*MIB + (increment if current else 0)
                        measurements = [
                            dict(LifetimePeakAfterCallBytes=95 if current and violations else 80 if current else 100,
                                 AllocatedBytes=warm + (startup if i==0 else 0),
                                 RetainedHeapDeltaBytes=2*MIB if current and violations else 0,
                                 ElapsedMilliseconds=(11000 if i==0 else 2000) if current and violations else 1200)
                            for i in range(4)]
                        data = dict(StageAvailable=True, AllReleasedObjectsCollected=True,
                                    Unit="ProductionCaptureFromFile", InputSha256=name,
                                    SemanticSummary={}, ApplicationAssemblySha256=label,
                                    Measurements=measurements)
                        (folder / (name+".json")).write_text(json.dumps(data))
            output = root / "assessment.json"
            subprocess.run([sys.executable, str(EVALUATOR), str(root), str(output),
                            "--platform", "Synthetic"], check=True, capture_output=True)
            return json.loads(output.read_text())

    def test_increment_boundary_and_absolute_proxy(self):
        for increment, passed in ((MIB-1, True), (MIB, True), (MIB+1, False), (-1, True)):
            with self.subTest(increment=increment):
                report=self.evaluate(increment)
                self.assertEqual(report["StartupProxyPass"], passed)
                self.assertEqual(report["Rows"][0]["Trials"][0]["IncrementalStartupAllocationProxyBytes"], increment)
                self.assertGreater(report["Rows"][0]["Trials"][0]["CurrentStartupAllocationProxyBytes"], MIB)
                self.assertEqual("IncrementalStartupExceeded" in report["Dispositions"], not passed)

    def test_independent_violations(self):
        report=self.evaluate(MIB+1, violations=True)
        self.assertEqual(set(report["Dispositions"]), {"ScopeIncomplete", "RejectForPeak",
            "WarmTimeExceeded", "FirstTimeExceeded", "WarmAllocationExceeded",
            "RetainedHeapExceeded", "IncrementalStartupExceeded"})
        self.assertFalse(report["ProductAccepted"])
        self.assertFalse(report["RealWorkerBudgetAccepted"])
        self.assertFalse(report["Windows20Inferred"])

    def test_measured_bounds_never_product_acceptance(self):
        report=self.evaluate(0, full=True)
        self.assertEqual(report["Dispositions"], ["MeetsMeasuredBoundsOnly"])
        self.assertFalse(report["ProductAccepted"])
        self.assertFalse(report["RealWorkerBudgetAccepted"])

if __name__ == "__main__":
    unittest.main()
