# MPC-UI-02-A06-V01 — Canonical B-Rep to render mesh discovery

Date: 2026-12-18 (Europe/Istanbul). Classification: VERIFY, documentation only.
Start / reviewed experiment HEAD: 1358a50f38f19f4add6e44bdc84c03415cb1c2d2.
Reviewed Core/Desktop baseline: 38c933218b7b323c3630afdc597e608dd3459017.

## Prior gate evidence

A05-S02 exact-head run 50272511622: both jobs successful. Headless contract
23/23, isolated dependencies, build 0 warnings/errors. Windows adapter reported
8 positions, 12 triangles and 12 face associations, 36 output positions/indices,
3 verified rejection cases; 22 external packages unchanged. WARP Level_11_0,
5 frames, 12/12 triangles, 2176 ms observed. Artifact 17215887718: 884x561
positive/hidden PNGs; blue pixel counts 63229/411, center 61285/0. This validates
synthetic mesh-to-render delivery, not B-Rep tessellation or physical GPU.

## Verify-first observations

Reviewed source at the above baseline (paths relative to repository root):

- src/MPC.Application/Step/StepImportApplicationService.cs: ExecuteCore uses
  ImportUnitPrecheck.EnsureCompatible(inventory, solid root source entity ID),
  StepCanonicalMappingOperation.Create and Map, then
  CanonicalTopologyAssembler.Assemble(solid). Public StepImportResult returns
  summary/diagnostics; it does not return the canonical Solid or render data.
  Do not reconstruct geometry from counts or introduce another STEP reader.
- src/MPC.Application contains ImportUnitPrecheck: for the selected root's
  admitted 3D representation context the precheck requires the supported mm
  and radian SI assignments (optional steradian); unsupported conversion/unit/
  transform paths are rejected. This is an admission gate, not a general unit
  converter. Do not infer units from numeric coordinates, other contexts or
  filename; propagate verified units for a future admitted STEP document.
- src/MPC.Mapping/CanonicalTopologyAssembler.cs and
  CanonicalTopologyAssemblyResult.cs: assembly verifies and publishes
  topology; the result owns the Solid and PublishedTopology. The assembly
  result is an internal-to-the-operation opportunity, not a published
  Application geometry transport contract.
- src/MPC.Mapping.Step/StepCanonicalMappingOperation.cs owns FaceIdentities.
  src/MPC.Application/Manufacturing/ManufacturingRegion.cs demonstrates an
  explicit source-face ID to canonical Face lookup with document fingerprint.
  Canonical GUIDs are generated per object construction, not persistent STEP
  identity. Use snapshot-local face ordinals with an explicit mapping/provenance
  outside the neutral mesh; do not claim cross-import GUID stability.
- src/MPC.Topology/Primitives: Face owns Surface, OuterLoopUse, InnerLoopUses
  and Orientation; EdgeUse endpoint ordering, LoopUse direction and Face
  orientation are separate concerns. A closed loop is not proof of planar
  convexity, and Shell.IsClosed (edge reference incidence twice) is not a
  comprehensive manifold/orientation certificate. Vertex.Position supplies
  canonical double coordinates. A Line3D is unbounded; use trimmed edge
  endpoints, not arbitrary line origin/length. No silent healing or loss
  of holes, orientation or trims.
- src/MPC.Geometry and src/MPC.Topology target net8.0. The independent
  experimental MPC.Mesh.Contract targets net10.0 with no graphics/Core
  dependencies. A net8 Core project cannot depend on that net10 contract.
  Existing root and desktop SDK pins are distinct. Proposed first producer
  is a separate headless net10 experimental consumer of canonical net8
  Geometry/Topology plus the neutral mesh contract. Prove SDK/target restore,
  graph and build first; if not feasible, stop and review a separately versioned
  neutral interchange boundary. No retargeting, root SDK edits or reverse
  Core reference to resolve a failed experiment.
- No source filename matching mesh/tessellation/triangulation was found in
  the reviewed Core tree; this is filename-level discovery, not exhaustive
  proof of algorithm absence.

## Proposed bounded next candidate (A06-S01; not implemented)

Synthetic canonical Face -> neutral MeshSnapshot, headless, no renderer, no
STEP parser, no product solution or Worker changes. Use real Geometry/Topology
objects, not substitute DTOs. Accept only a single plane-supported simple
strictly convex straight-edge outer loop (triangle or quadrilateral), without
inner loops, duplicate/near-degenerate or nonfinite vertices. Explicit
unitless synthetic coordinates and revision/local face mapping. Do not force
a normal/flip solely from screen appearance: define and verify the use
directions and face-oriented plane normal against the emitted CCW triangle
cross products in the declared frame. Reject inconsistent or unsupported
inputs with a deterministic diagnostic and no partial snapshot. Establish
explicit test tolerances for coplanarity, orientation, convexity and area;
do not extrapolate these to arbitrary model scale without evidence.

Candidate tests: 1/2 triangles respectively; exact expected bounds/area,
triangle area sum matches polygon area; face association for every triangle;
reversed edge/loop/face use combinations, translated and oblique plane;
reject curved/nonplanar edges, holes, concave/self-intersecting or collinear
loops, invalid topology/coordinates, out-of-envelope coordinates or mesh caps.
No normal/face data loss or mutable alias; repeat measurements without
establishing unmeasured production performance claims. Separate headless
dependency/SDK validation; retain existing CI unchanged unless a dedicated
new build gate approves a narrow experiment job.

## First STEP target (later dedicated gate, not a completed operation)

tests/MPC.Tests/TestData/Step/Golden/T001_PRISM.step: actual SolidWorks AP214
fixture at this baseline, root #63 MANIFOLD_SOLID_BREP, shell #79; source
contains 6 ADVANCED_FACE and PLANE, 12 EDGE_CURVE and LINE, 8 VERTEX_POINT,
6 FACE_OUTER_BOUND and no FACE_BOUND. Unit contexts #61 and #89 list mm/rad/
steradian assignments; require the existing selected-root admission gate rather
than relying on this source inspection. The existing
tests/MPC.Application.Tests/Step/StepImportApplicationServiceTests.cs test
Execute_T001Prism_ReportsCanonicalTopologySummary asserts 6 faces, 12 edges,
8 vertices. Candidate expectation: 12 render triangles across the six
rectangular planar faces, each associated with its true source face. Verify
bounds, area, outward winding and provenance independently before rendering;
don't assume equal render vertex count (sharp seams may duplicate vertices).

Future dedicated Verify/New Build Gate for a read-only canonical geometry
extraction/producer operation using the existing guarded import/map/assembly
pipeline and preserving document fingerprint, selected root, verified unit
and per-face provenance. No change to existing summary or Worker transport
semantics; no bypass of the unit guard. Evaluate a new explicit application
operation only at that later gate, with separate product approval if required.
Curved/trimmed faces, holes, concavity, chordal/angular tolerances and large
models require later, separately bounded tessellation and performance gates.

## Disposition

Discovery documented; no new build authorized by this document itself.
Production renderer adoption HOLD: exact distribution/license terms,
dependency maintenance risk and physical GPU acceptance remain unresolved.
No merge, product integration, CAD format change, CAM/toolpath, graphics
dependency upgrade, or local workstation change. Remote document-only CI
and reviewed closing SHA are required before a subsequent implementation gate.
