"""Verify reviewed third-party package evidence and published file ownership."""
import json
import os
from pathlib import Path, PurePosixPath


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def notice_rows(row):
    return sorted((x["path"], x["bytes"], x["sha256"]) for x in row["noticeFiles"])


def asset_groups(row):
    return {kind: sorted(paths) for kind, paths in row["selectedAssets"].items()}


def verify(review, license_rows, lock, publish, deps):
    require(review["schemaVersion"] == 1 and review["distributionDecision"] == "HOLD",
            "Review register cannot imply distribution approval.")
    rows = review["packages"]
    expected = {r["package"] + "/" + r["version"]: r for r in rows}
    actual = {r["package"] + "/" + r["version"]: r for r in license_rows}
    require(len(rows) == len(expected) == len(license_rows) == len(actual) == 22,
            "Expected exact reviewed 22-package inventory.")
    require(set(expected) == set(actual), "Package identities/versions changed.")
    require(len(lock["dependencies"]) == 1, "Unexpected lock targets.")
    locked = {name + "/" + p["resolved"]: p
              for name, p in next(iter(lock["dependencies"].values())).items()
              if p["type"] != "Project"}
    require(set(locked) == set(expected), "Lock package set differs from review.")
    for key, row in expected.items():
        observed = actual[key]
        require(locked[key]["contentHash"] == row["contentHash"], f"Package content hash drift: {key}")
        for field in ("dependencyType", "licenseType", "license", "legacyLicenseUrl"):
            require(row[field] == observed[field], f"License metadata drift: {key}/{field}")
        require(notice_rows(row) == notice_rows(observed), f"Notice bytes/hash drift: {key}")
        require(asset_groups(row) == asset_groups(observed), f"Selected assets drift: {key}")
        if row["licenseType"] == "file":
            require(observed["licenseFilePresent"] is True, f"Declared license file absent: {key}")

    target_name = deps["runtimeTarget"]["name"]
    require(target_name == publish["runtimeTarget"] and publish["architecture"] == "X64",
            "Wrong publish configuration.")
    target = deps["targets"][target_name]
    deps_packages = {k for k, v in deps["libraries"].items() if v["type"] == "package"}
    require(deps_packages <= set(expected), "Unreviewed dependency manifest package.")
    require(deps_packages <= set(target), "Dependency manifest package missing from target.")
    ownership = {}
    for key, row in expected.items():
        claims = []
        node = target.get(key, {})
        require(not node.get("native") and not node.get("runtimeTargets"),
                f"New native/RID publish assets need review: {key}")
        for path in node.get("runtime", {}):
            if PurePosixPath(path).name != "_._":
                claims.append(PurePosixPath(path).name)
        for path, metadata in node.get("resources", {}).items():
            p = PurePosixPath(path)
            locale = metadata.get("locale", p.parent.name)
            claims.append(locale + "/" + p.name)
        require(sorted(claims) == sorted(row["publishedFiles"]),
                f"Published file ownership drift: {key}: {claims}")
        for path in claims:
            require(path not in ownership, f"Ambiguous file ownership: {path}")
            ownership[path] = key
    published = {f["path"] for f in publish["files"]}
    require(len(published) == publish["fileCount"] == len(publish["files"]),
            "Duplicate or missing publish inventory paths.")
    own = set(review["ownPublishedFiles"])
    require(not own.intersection(ownership), "Internal/third-party file ownership overlap.")
    require(published == own | set(ownership), "Unclassified or missing published file.")
    require(len(ownership) == 45, "Expected exact reviewed third-party publish file count.")
    require(sum(bool(r["publishedFiles"]) for r in rows) == 19, "Runtime package coverage drift.")
    return {"result": "LICENSE_EVIDENCE_RECONCILIATION_PASS",
            "distributionDecision": "HOLD",
            "packages": len(expected), "publishedPackages": 19,
            "restoreOnlyPackages": 3, "thirdPartyPublishedFiles": len(ownership),
            "unclassifiedFiles": 0, "evidenceStatusCounts": {
                status: sum(r["evidenceStatus"] == status for r in rows)
                for status in sorted({r["evidenceStatus"] for r in rows})}}


def main():
    root = Path(__file__).resolve().parent
    temp = Path(os.environ["RUNNER_TEMP"])
    evidence = temp / "renderer-evidence"
    result = verify(read(root / "Reviewed-Package-License-Evidence.json"),
                    read(evidence / "licenses.json"), read(root / "packages.lock.json"),
                    read(evidence / "publish-dependency-audit.json"),
                    read(temp / "renderer-publish" / "MPC.Renderer.Probe.deps.json"))
    (evidence / "license-reconciliation.json").write_text(
        json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(result))


if __name__ == "__main__":
    main()
