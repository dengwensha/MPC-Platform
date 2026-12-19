"""CI-only verification of restored and published prototype dependency boundaries."""
import json
import os
from pathlib import Path


def read(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def packages(lock_path):
    deps = read(lock_path)["dependencies"]
    if set(deps) != {"net10.0-windows7.0"}:
        raise SystemExit("Unexpected Viewer target in lock.")
    return {key: value for key, value in deps["net10.0-windows7.0"].items()
            if value["type"] != "Project"}


if packages("packages.lock.json") != packages("../experiments/MPC.Renderer.Probe/packages.lock.json"):
    raise SystemExit("Viewer package graph differs from reviewed probe.")
presentation = read("../MPC.Viewer.Presentation/obj/project.assets.json")
if presentation["libraries"]:
    raise SystemExit("Presentation must have no external dependencies.")
frameworks = presentation["project"]["frameworks"]
if set(frameworks) != {"net10.0"} or set(frameworks["net10.0"].get("frameworkReferences", {})) != {"Microsoft.NETCore.App"}:
    raise SystemExit("Presentation must use only the neutral .NET runtime.")

viewer = read("obj/project.assets.json")
projects = {key.split("/")[0] for key, value in viewer["libraries"].items()
            if value["type"] == "project"}
expected = {"MPC.Mesh.Contract", "MPC.Viewer.Presentation", "MPC.StepMesh.Preview",
            "MPC.PlanarFace.Probe", "MPC.Application", "MPC.Connectors",
            "MPC.Connectors.Step", "MPC.Geometry", "MPC.Mapping", "MPC.Mapping.Step", "MPC.Topology"}
if projects != expected:
    raise SystemExit(f"Unexpected project references: {projects}")
deps = read(Path(os.environ["RUNNER_TEMP"], "viewer-publish", "MPC.Viewer.deps.json"))
runtime_projects = {key.split("/")[0] for key, value in deps["libraries"].items()
                    if value["type"] == "project"}
if runtime_projects != expected | {"MPC.Viewer"}:
    raise SystemExit(f"Unexpected published projects: {runtime_projects}")

print("VIEWER_DEPENDENCY_ISOLATION_PASS")
