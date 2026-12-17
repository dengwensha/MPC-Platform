"""MS07 baseline: separate fresh target/R-U processes, exact historical metadata comparison.
Raw process output and intermediate snapshots remain on runner; publish summary only.
"""
import hashlib
import json
import os
import pathlib
import platform
import shutil
import subprocess
import sys
import tempfile

root = pathlib.Path.cwd()
app, probe, corpus, output = map(lambda x: pathlib.Path(x).resolve(), sys.argv[1:])
output.mkdir(parents=True, exist_ok=True)
history = root / "docs/reviews/Tooling/evidence/M2-Target-v1/run-1"
manifest = json.loads((root / "docs/reviews/Tooling/evidence/M2-Manifest-v1-T3/Validation.json").read_text(encoding="utf-8"))
names = ["T001_PRISM.step", "T002_SPHERE.step", "T003_CYLINDER.step",
         "T101_BASIC_POCKET.step", "T103_MULTIPLE_ISLANDS.step",
         "P01-R01-Prismatic.STEP", "P01-R02-InternalBoundaries.STEP",
         "P01-R03-CurvedSurfaces.STEP"]
rows = {r["InputName"]: r for r in manifest["Rows"]}
def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest().upper()
def fingerprint(data):
    return hashlib.sha256(json.dumps(data, sort_keys=True, separators=(",", ":"), ensure_ascii=True).encode()).hexdigest().upper()
report = {"Scope": "Uncapped target capture/read/gate; separate independent R-U; no product or Job-budget acceptance",
          "Sha": os.environ.get("GITHUB_SHA"), "Platform": platform.platform(),
          "Runtime": subprocess.check_output(["dotnet", "--version"], text=True).strip(),
          "ProbeSha256": digest(probe), "Cases": [], "Outcome": "INCOMPLETE"}
excluded = {"ApplicationAssemblySha256", "ReaderAssemblySha256", "IndependentCapturedSha256",
            "IndependentPrecheck", "IndependentPrecheckReason", "Measurement"}
def semantics(snapshot):
    return {k: v for k, v in snapshot.items() if k not in excluded}
def trial(source, inputdir, mode, iteration, work):
    target = work / (mode + "-" + str(iteration))
    target.mkdir()
    result = subprocess.run(["dotnet", str(probe), str(app), str(inputdir), str(target), mode],
                            capture_output=True, timeout=120, check=False)
    if result.returncode != 0:
        raise RuntimeError("process-exit:" + str(result.returncode))
    snapshot = json.loads((target / (source.name + ".json")).read_text(encoding="utf-8"))
    m = snapshot["Measurement"]
    if m["PeakWorkingSetBytes"] <= 0 or m["PeakPagefileBytes"] <= 0 or m["ManagedAllocatedBytes"] < 0 or m["ElapsedMs"] <= 0:
        raise RuntimeError("measurement-incomplete")
    return snapshot
ok = True
try:
    with tempfile.TemporaryDirectory(prefix="mpc-ms07-") as folder:
        temp = pathlib.Path(folder)
        for index, name in enumerate(names):
            record = {"InputName": name, "Trials": [], "Outcome": "FAIL"}
            report["Cases"].append(record)
            try:
                if name.startswith("T"):
                    # Read exact tracked bytes, not Windows checkout newline conversions.
                    relative = "tests/MPC.Tests/TestData/Step/Golden/" + name
                    source = temp / name
                    source.write_bytes(subprocess.check_output(["git", "show", "HEAD:" + relative]))
                    record["CheckoutSha256"] = digest(root / relative)
                    record["TrackedBlobSha256"] = digest(source)
                    record["CheckoutDiffersFromBlob"] = record["CheckoutSha256"] != record["TrackedBlobSha256"]
                else:
                    candidates = list(corpus.rglob(name))
                    if len(candidates) != 1:
                        raise RuntimeError("input-count")
                    source = candidates[0]
                if digest(source) != rows[name]["InputSha256"]:
                    raise RuntimeError("input-identity")
                expected = json.loads((history / (name + ".json")).read_text(encoding="utf-8"))
                if expected["InputSha256"] != rows[name]["InputSha256"] or expected["RecordCount"] != rows[name]["RecordCount"]:
                    raise RuntimeError("historical-identity")
                case = temp / str(index)
                inputdir = case / "input"
                inputdir.mkdir(parents=True)
                local = inputdir / name
                shutil.copyfile(source, local)
                record["InputSha256"] = digest(local)
                record["HistoricalFingerprint"] = fingerprint(semantics(expected))
                ru = trial(local, inputdir, "ru", 0, case)
                ru_equal = all(ru[k] == expected[k] for k in ("IndependentCapturedSha256", "IndependentPrecheck", "IndependentPrecheckReason"))
                record["IndependentRuEqual"] = ru_equal
                record["IndependentRuMeasurement"] = ru["Measurement"]
                case_ok = ru_equal
                for iteration in range(1, 6):
                    snapshot = trial(local, inputdir, "target", iteration, case)
                    observed = semantics(snapshot)
                    reference = semantics(expected)
                    differences = sorted(k for k in observed.keys() | reference.keys() if k not in observed or k not in reference or observed[k] != reference[k])
                    case_ok &= not differences
                    record["Trials"].append({"Iteration": iteration, "Fingerprint": fingerprint(observed),
                        "HistoricalEqual": not differences, "DifferentFields": differences,
                        "RecordCount": snapshot["RecordCount"], "TargetStatus": snapshot["TargetStatus"],
                        "ApplicationAssemblySha256": snapshot["ApplicationAssemblySha256"],
                        "ReaderAssemblySha256": snapshot["ReaderAssemblySha256"], "Measurement": snapshot["Measurement"]})
                case_ok &= digest(local) == record["InputSha256"] == digest(source)
                case_ok &= len({t["Fingerprint"] for t in record["Trials"]}) == 1
                record["Outcome"] = "PASS" if case_ok else "FAIL"
                ok &= case_ok
            except Exception as exc:
                record["ErrorType"] = type(exc).__name__
                if isinstance(exc, RuntimeError):
                    record["ErrorCode"] = str(exc)
                ok = False
            print(name, record["Outcome"], record.get("ErrorCode", ""), "checkout-differs=" + str(record.get("CheckoutDiffersFromBlob", "n/a")), flush=True)
    report["Outcome"] = "SCOPED_PASS" if ok and len(report["Cases"]) == 8 else "FAIL"
finally:
    (output / "MS07.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
print("MS07 baseline", report["Outcome"], flush=True)
sys.exit(0 if report["Outcome"] == "SCOPED_PASS" else 1)
