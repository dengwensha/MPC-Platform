# MPC-UI-02-A05-V01 — Renderer-neutral mesh contract discovery

Date: 2026-12-18 Europe/Istanbul. Class: VERIFY (design only).
Start / reviewed probe HEAD: `6e1f4639f9522b60313ef42f60e10cda791b535f`.
Reviewed Desktop/Core baseline: `38c933218b7b323c3630afdc597e608dd3459017`.
Scope: evidence reconciliation and contract discovery; no product code,
adapter, renderer package, Core/Worker reference, or distribution change.

## A04-FIX01 evidence disposition

Exact-head run 50255676295, artifact 17208206775:
- Lock target net10.0-windows7.0 matched assets target net10.0-windows
  by all 22 package identities/versions; locked restore, audit and inventory PASS.
- Build: 0 warnings/errors. WARP Level_11_0, 5 frames, 12 source/reported
  triangles, 1845 ms observation. Pixel control: 884 x 561, 63228/411 blue
  pixels (61285/0 center), PASS.
- 9 MIT expressions; 5 Helix package LICENSE files inspected in the artifact,
  identical MIT text, SHA256 a435ff246d1054a24874ad9bc4b896484ab0920ffb1fff85d836cd20d7214c13.
  19/22 rows have selected runtime assets, including all six SharpDX packages.
  Microsoft.NETCore.Platforms, NETStandard.Library and CodeAnalysis.Analyzers
  have no selected runtime assets in this restore. This is not a publish inventory.
  The two legacy Microsoft packages carry third-party notices, not conclusive
  package license terms; all six SharpDX packages have no captured notice file.
- A04 evidence collector and FIX01 verification complete; product adoption HOLD
  for exact distribution terms, maintenance risk and physical GPU evidence.
  No merge of this isolated experiment.

## Verify-first findings at the reviewed baseline

- Recursive source tree has no filenames containing mesh, tessellat, triangulat,
  render or visualiz. This is a filename discovery result, not an exhaustive
  semantic proof of absence.
- desktop/MPC.Desktop/MPC.Desktop.csproj is WPF with no graphics or Core
  package/project reference; MainWindowViewModel only owns a status value.
- src/MPC.Geometry/Primitives/{Point3D,Vector3D}.cs use immutable double
  coordinate triples. Their shape does not establish the unit or coordinate
  frame of an imported document.
- src/MPC.Topology/Primitives/Face.cs owns a Guid allocated on construction,
  surface, oriented outer loop and inner loop uses; FaceOrientation distinguishes
  Forward/Reversed. The generated Guid is not a stable STEP entity identity
  across independent imports.
- src/MPC.Application/Step/StepImportResult.cs exposes status, summary and
  diagnostics; StepImportSummary exposes counts and source solid entity ID,
  not face geometry or a triangle mesh.
- src/MPC.Contracts/WorkerOperationResult.cs exposes version, request ID, status,
  artifact path, summary and diagnostics. Do not change its transport contract
  or infer a mesh from a summary/artifact path.
- Unit risk record docs/reviews/Tooling/RU-Current-Import-Unit-Risk.md explicitly
  warns against assuming SI normalization from source numeric coordinates.
  Actual admitted unit/normalization policy must be verified at the future
  canonical producer gate; no implicit mm assumption in the display contract.

New build is NOT authorized by this discovery; no product capability is claimed.
A future isolated synthetic mesh contract experiment is a candidate only after
its dedicated Verify/New Build Gate. Product renderer integration is blocked
until the existing adoption gate is accepted independently.

## Proposed minimum V1 data boundary

A renderer-independent immutable snapshot, owned by a presentation-neutral
contract; no WPF/Helix/SharpDX/DirectX types and no reference to canonical
B-Rep classes or mutable model objects. No dependency on any CAD vendor.
Candidate fields (names illustrative, not an implemented API):
- format version, model snapshot/revision identifier; coordinate frame
  (right-handed, Z-up proposed) and explicit verified length unit or unitless
  synthetic space; unknown unit is not accepted for dimensional display.
- finite double XYZ positions; indexed triangles with three zero-based integer
  indices, declared counter-clockwise winding viewed from the outward side,
  not assumed to be the GPU backend's convention.
- optional per-vertex normals only if complete, finite and nonzero; sharp
  seams may require duplicated vertex positions. Core orientation and any
  frame conversion are the producer's explicit responsibility.
- per-triangle source-face association scoped to the snapshot, or explicitly
  synthetic/unassociated. Future STEP identity needs provenance and revision;
  no cross-import persistence promise from topology Guid.
- bounds derived from positions, not independently trusted metadata;
  no renderer objects, material library, camera, toolpath or GPU resource handle.

For V1 reject empty geometry, nonfinite coordinates, incomplete index triples,
out-of-range or duplicate indices within a triangle, zero-area triangles,
invalid normal cardinality, mismatched association lengths, invalid unit/frame
and excessive allocation before copying. Define size limits by measured
requirements before accepting arbitrary documents. No machine-ready claim from
a visual approximation. Winding/trim/coverage correctness belongs to the
canonical tessellation producer and its future tests.

## Next candidate acceptance (not implemented)

1. A fixed synthetic cube: indexed mesh, 12 triangles, expected bounds and
   known association; no dependency on Core or graphics packages.
2. Negative fixtures: nonfinite, index bounds/count, degenerate triangles,
   partial normals/associations, unknown dimensional unit, mutation of caller
   inputs after construction; deterministic errors and immutable ownership.
3. Standalone package-free build and executable tests; dependency manifest
   verifies no Core/WPF/Helix/SharpDX reference. Test independent of GPU.
4. Separate later adapter converts positions/normals/winding to backend types
   and verifies the same cube PNG. Canonical B-Rep tessellation only after
   source-face association, explicit verified units, trimmed face and hole
   coverage, surface deviation and memory-budget acceptance. STEP first, not
   a competing CAD parser. No automatic healing, machining or toolpath scope.

Discovery only. No change to Core, UI code, worker or `packages.lock.json`.
