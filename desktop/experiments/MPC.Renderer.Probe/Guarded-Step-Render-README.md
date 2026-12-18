# MPC-UI-02-A07-S03 — Real STEP render proof

Date: 2026-12-18 Europe/Istanbul. [NEW BUILD], experiment only.
Start / reviewed HEAD: 38b31c806cb13885fd2460b811997ee8ef372b05.
Prior exact-head CI 50280125348 all 4 jobs PASS, 549 Application tests,
zero build warnings/errors. Artifact 17219302687 ZIP SHA256 independently
verified 3cf90722a67600cb91cb87dd9f274910a051814454653f42aa770d6f30fb77b3;
JSON SHA256 7F1EA8089F7D9F9C6EE2C02CD8B0E74D4DCB0ACC962EB62C5F59D8645DBB88E3.
Actual source A7270A9C6A1ACFB9769BF6AFCF6C1EA527E0FA80610C11931F68884498E76716,
root #63, 24 positions, 12 triangles, area 23200, signed volume 160000.
No synthetic or replacement mesh.

BUILD JUSTIFIED: existing Helix probe only accepts unitless synthetic data
with exactly representable float coordinates and no supplied normals. Actual
T001 data carries mm, normals, and sub-ULP residuals around 7e-15 mm.
Keep cube path and its 3 rejection controls unchanged. Add a distinct
fixture-specific evidence loader and adapter, not a public file importer.
Validate bounded JSON, SHA256 sidecar, actual source identity, units/frame,
revision, counts, bounds, six face identities and triangle associations,
outward orientation and independently recomputed area/volume. Four negative
controls (hash, unit, face ID, volume); original evidence revalidated.
This is a consistency check of same-run CI artifact, not signature-based trust.

Float adapter preserves 24 positions, 36 original indices and supplied
axis-aligned normals; no scaling, welding or rounding in canonical data.
Coordinate conversion checks finite values and max absolute error <= 1e-5 mm,
logs observed error; post-float winding must agree with supplied normals.
Probe-only limit, not machining precision, no claim for large-scale CAD.

Use pinned actions/download-artifact v4.3.0 (d3f86a106a0bac45b974a628896c90dbdf5c8093)
in same workflow; renderer depends on successful step-mesh job. Preserve
existing cube WARP frame, hidden PNG, dependency audit and 22-package lock;
then render the real mesh in a separate process, camera centered on model
at actual mm scale. Require actual reported 12 triangles and positive/hidden
pixel checks at the existing thresholds, save step-prism.png, step-empty.png,
step-render.log and exact input/sidecar into renderer evidence. No general
STEP renderer acceptance or product/SDK/package dependency changes.
Product adoption remains HOLD for distribution/maintenance/physical GPU
and independently reviewed Application handoff. No merge or local PC changes.
