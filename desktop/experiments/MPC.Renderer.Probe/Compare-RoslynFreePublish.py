"""UI-MS3-A02: compare a disposable publish copy without Roslyn, never deploy."""
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess


def is_roslyn(name):
    name = name.lower()
    return name == "microsoft.codeanalysis" or name.startswith("microsoft.codeanalysis.")


def inventory(root):
    return {
        p.relative_to(root).as_posix(): {
            "bytes": p.stat().st_size,
            "sha256": hashlib.sha256(p.read_bytes()).hexdigest().upper(),
        }
        for p in sorted(root.rglob("*")) if p.is_file()
    }


def package_name(key):
    return key.split("/", 1)[0]


def prepare(source, candidate, report):
    before = inventory(source)
    expected = {entry["path"]: {"bytes": entry["bytes"], "sha256": entry["sha256"]}
                for entry in report["files"]}
    if before != expected:
        raise RuntimeError("Baseline publish files differ from audited bytes.")
    shutil.copytree(source, candidate)
    removed = {path: data for path, data in before.items()
               if is_roslyn(Path(path).stem)}
    if set(removed) != {entry["path"] for entry in report["roslynFiles"]}:
        raise RuntimeError("Removal scope differs from the baseline report.")
    if len(removed) != 28 or sum(x["bytes"] for x in removed.values()) != report["roslynBytes"]:
        raise RuntimeError("Expected exact audited Roslyn file family (2 assemblies, 26 resources).")
    for path in removed:
        (candidate / path).unlink()
    deps_name = "MPC.Renderer.Probe.deps.json"
    deps_path = candidate / deps_name
    deps = json.loads(deps_path.read_text(encoding="utf-8"))
    removed_nodes = {key for key in deps["libraries"] if is_roslyn(package_name(key))}
    if removed_nodes != {"Microsoft.CodeAnalysis.Common/4.11.0", "Microsoft.CodeAnalysis.CSharp/4.11.0"}:
        raise RuntimeError(f"Unexpected runtime package nodes: {removed_nodes}")
    for key in removed_nodes:
        del deps["libraries"][key]
    for target in deps["targets"].values():
        for key in list(target):
            if is_roslyn(package_name(key)):
                del target[key]
            else:
                refs = target[key].get("dependencies", {})
                for ref in list(refs):
                    if is_roslyn(ref):
                        del refs[ref]
    deps_path.write_text(json.dumps(deps, indent=2) + "\n", encoding="utf-8")
    after = inventory(candidate)
    if set(before) - set(after) != set(removed) or set(after) - set(before):
        raise RuntimeError("Unexpected publish file addition/removal.")
    if {p for p in after if before[p] != after[p]} != {deps_name}:
        raise RuntimeError("Only the copied runtime manifest may change.")
    return before, after, removed, removed_nodes


def marker(log, result):
    values = []
    for line in log.splitlines():
        try:
            value = json.loads(line)
        except ValueError:
            continue
        if isinstance(value, dict) and value.get("result") == result:
            values.append(value)
    if len(values) != 1:
        raise RuntimeError(f"Expected one {result} marker, found {len(values)}.")
    return values[0]


def run_mode(candidate, evidence, env, mode, log_name):
    process = subprocess.run(
        ["dotnet", str(candidate / "MPC.Renderer.Probe.dll"), mode],
        cwd=candidate, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
        text=True, encoding="utf-8", errors="replace", timeout=90, check=False)
    (evidence / log_name).write_text(process.stdout, encoding="utf-8")
    print(process.stdout, flush=True)
    if process.returncode:
        raise RuntimeError(f"{mode} failed with exit code {process.returncode}; see {log_name}.")
    return process.stdout


def main():
    temp = Path(os.environ["RUNNER_TEMP"]).resolve()
    source = temp / "renderer-publish"
    candidate = temp / "renderer-no-roslyn-experiment"
    baseline = temp / "renderer-evidence"
    evidence = baseline / "no-roslyn-experiment"
    evidence.mkdir()
    report = json.loads((baseline / "publish-dependency-audit.json").read_text(encoding="utf-8"))
    before, after, removed, nodes = prepare(source, candidate, report)
    # No package restore, build, installer, or probing-path modifications of the original.
    env = os.environ.copy()
    for key in ("DOTNET_ADDITIONAL_DEPS", "DOTNET_SHARED_STORE", "DOTNET_STARTUP_HOOKS"):
        env.pop(key, None)
    env.update(MPC_RENDER_EVIDENCE_DIR=str(evidence),
               MPC_STEP_MESH_INPUT_DIR=str(temp / "step-mesh-input"),
               MPC_AUDIT_HEAD=report["pullRequestHead"],
               MPC_AUDIT_CHECKOUT=report["checkoutCommit"])
    log = run_mode(candidate, evidence, env, "--publish-audit", "publish-audit.log")
    marker(log, "PUBLISH_DEPENDENCY_AUDIT_PASS")
    stripped = json.loads((evidence / "publish-dependency-audit.json").read_text(encoding="utf-8"))
    if stripped["roslynFiles"] or stripped["roslynManifest"] or stripped["roslynBytes"] != 0:
        raise RuntimeError("Roslyn assets remain in the experimental publish.")
    referencers = [x for x in stripped["managedAssemblies"] if x["Name"] == "HelixToolkit.SharpDX"]
    if len(referencers) != 1 or len(referencers[0]["RoslynReferences"]) != 2:
        raise RuntimeError("Expected unmodified Helix assembly with its static Roslyn references.")

    modes = [
        ("--ci", "CUBE", "render.log", "PIXEL_SMOKE_PASS", ("cube.png", "empty.png")),
        ("--step-ci", "T001_STEP", "step-render.log", "STEP_GEOMETRY_ORACLE_PASS",
         ("step-prism.png", "step-empty.png")),
        ("--step-rotated-ci", "T001_STEP_ROTATED", "step-rotated-render.log",
         "STEP_GEOMETRY_NEGATIVE_CONTROL_PASS", ("step-rotated.png", "step-rotated-empty.png")),
    ]
    results = []
    for mode, name, log_name, gate, images in modes:
        log = run_mode(candidate, evidence, env, mode, log_name)
        proof = marker(log, gate)
        frame = marker(log, "RENDER_FRAME_OBSERVED")
        observed = marker(log, "PUBLISH_RUNTIME_OBSERVATION")
        if frame["mode"] != name or frame["reportedTriangles"] != 12:
            raise RuntimeError("Render mode or triangle count changed.")
        if observed["mode"] != name or observed["architecture"] != "X64" or observed["loadedRoslyn"]:
            raise RuntimeError("Unexpected runtime assembly observation.")
        for image in images:
            if not (evidence / image).is_file():
                raise RuntimeError(f"Missing {image}.")
        if name != "CUBE":
            reference = marker((baseline / log_name).read_text(encoding="utf-8-sig"),
                               "MPC_STEP_RENDER_ADAPTER_PASS")
            actual = marker(log, "MPC_STEP_RENDER_ADAPTER_PASS")
            if any(actual[k] != reference[k] for k in ("sourceSha256", "meshSha256", "meshContentSha256")):
                raise RuntimeError("Candidate rendered a different STEP source or mesh.")
        results.append({"mode": name, "frame": frame, "runtime": observed, "gate": proof})
    if inventory(source) != before or inventory(candidate) != after:
        raise RuntimeError("A render changed the original or copied publish files.")
    result = {
        "result": "ROSLYN_FREE_EXPERIMENT_PASS",
        "pullRequestHead": report["pullRequestHead"],
        "baselineBytes": sum(x["bytes"] for x in before.values()),
        "candidateBytes": sum(x["bytes"] for x in after.values()),
        "removedFiles": removed,
        "removedRuntimeNodes": sorted(nodes),
        "modes": results,
    }
    # Deliberately distinguish bounded experiment success from a product decision.
    (evidence / "comparison.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({**result, "removedFiles": list(removed)}), flush=True)


if __name__ == "__main__":
    main()
