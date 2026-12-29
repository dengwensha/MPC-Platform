# MPC-UI-02-A01-V01 — Canonical geometry capability audit

Date: 2026-12-20 (Europe/Istanbul). Classification: VERIFY. Baseline: `768cc56738b1c8dbd7544be62562bb9fa71b8c66`, foundation PR #156 (draft; main unchanged). User decision: bring visualization to the verified MPC canonical geometric capability envelope, then develop and verify both in sync. Parity means visualization of admitted canonical geometry within an explicit approximation tolerance, not duplicating a CAD kernel or changing the mathematical authority.

## Baseline evidence

- CL03 merge completion: [Desktop Foundation](https://github.com/dengwensha/MPC-Platform/actions/runs/50608443634) and [Full Validation](https://github.com/dengwensha/MPC-Platform/actions/runs/50608443702), 2/2 PASS, full regression 2298/2298, no warnings/errors. Merge checkout bcb60b48e2cfcdfa09e8adc794738c67dbfd5bd3 has zero changed files relative to baseline.
- [DR04-A1 evidence](../../evidence/MPC-UI-PV01/README.md) applies to bounded T001/T003/T101 prototype, not general product readiness; actual physical display proved for T001 only.
- Static code inspection of the exact baseline. Mapping type dispatch, individual mapping tests, full topology/solid mapping and rendered validation are different evidence levels. A type being mapped does not prove evaluation or tessellation, full-model import, geometry validity, or product eligibility.

## Surface capability vs rendering

Source: `src/MPC.Mapping.Step/StepAdvancedFaceGeometryMapper.cs` dispatches eight surface families. `tests/MPC.Tests/Mapping/Step/StepAdvancedFaceGeometryMapperTests.cs` explicitly exercises plane/cylinder/cone/sphere mapping. All rows are supported mapping branches, subject to mapper-specific input constraints and guards; not universal STEP conformance.

| Surface family | Canonical evidence | Current preview | Parity target / missing proof |
|---|---|---|---|
| Plane | Mapper + T001 real solid; T101 and T103 inner-boundary integration tests | Convex planar straight-sided triangle/quad faces and convex closed shell only; T001 displayed | Planar arbitrary valid loops (incl. nonconvex, inner loops and curved edges), bounded constrained triangulation |
| Cylinder | Explicit mapping unit test; T003 preview reaches controlled tessellation rejection | Reject | Periodic seam, curved shared-edge polylines, caps, outward normals |
| Cone | Explicit mapping unit test | Reject | Signed/degenerate cone semantics, apex, trims |
| Sphere | Explicit mapping unit test | Reject | Pole/seam handling, degeneracy, trimmed face |
| Toroidal | Explicit advanced-face dispatch, signed-toroidal admission policy | Reject | Verify exact accepted toroidal variants, seam and parametric domain |
| Degenerate toroidal | Separate explicit advanced-face dispatch | Reject | Dedicated degenerate cases; no assumption that regular torus evaluator suffices |
| B-spline surface with knots | Explicit advanced-face dispatch and canonical control-net contract | Reject | Position/derivative evaluation, knot/domain and trim handling |
| Rational B-spline surface | Explicit dispatch and B16 CI mapping/normal-query evidence (276/276 real surfaces) | Reject | Rational position/derivative evaluation, trim and boundary fidelity, independent oracle |

Source references: `src/MPC.Geometry/Primitives/BSplineSurface3D.cs`, `RationalBSplineSurface3D.cs`, `Cylinder3D.cs`, `Torus3D.cs`; `tests/MPC.Tests/Mapping/Step/StepGoldenPlanarBoundarySolidIntegrationTests.cs`; `tests/MPC.Application.Tests/Step/GuardedCanonicalGeometryProbeTests.cs`.

Actual full validation log: 276/276 real rational surfaces mapped; 276 regular unit normals with independent oracle; 1910/1910 real standard B-spline curves and owning edges mapped; 4/4 real rational B-spline curves and owning edges mapped. These are mapping/query results, **not** 276 or 1914 rendered faces, curves, or full solids. T002/T003 M2 TargetBoundOnly evidence is not geometry-validity proof.

## Curves, boundaries and topology

- `src/MPC.Mapping.Step/StepCanonicalReferenceResolver.cs`: dispatch for line, circle, standard/rational B-spline curves and edge curves. `tools/ci/B16SurfaceProbe/Program.cs`, B17CurveProbe, B18CurveProbe provide the above source mapping evidence.
- `src/MPC.Topology/Primitives/Face.cs` exposes Surface, outer LoopUse, inner LoopUses and Orientation. Loop and EdgeUse represent directed edge references, Edge stores its canonical curve and endpoint vertices. This is authoritative topology; no proximity-based healing or topology substitution.
- `src/MPC.Geometry/Contracts/ISurface3D.cs` and `ICurve3D.cs` are marker-like interfaces without a common parametric evaluation contract. Canonical BSpline types retain knots, degrees, control net and rational weights. `src/MPC.Application/Manufacturing/RationalBSplineNormalQuery.cs` supplies a specialized normal query; it is not a complete tessellation engine or general trim evaluator. Evaluation reuse/discovery belongs to next step; do not extend public canonical interfaces speculatively.
- Candidate tessellation requires canonical per-edge sampling shared across incident faces, respecting EdgeUse direction; consistent face boundary mapping in local parameter domain; handling of periodic seams, poles, inner loops, orientation, and deterministic face provenance. Vertices may be duplicated for normal discontinuities, but boundary positions and ordering must agree. Reject impossible/ambiguous cases with diagnostics, not geometry healing.

## Current preview constraints and ownership

`desktop/experiments/MPC.StepMesh.Preview/StepMeshPreviewService.cs` calls `StepCanonicalGeometryPreviewService` then `PlanarSolidTessellator.Create`. Guarded canonical import remains in Application; mesh producer is separate, renderer consumes neutral mesh only. Source fingerprint, root, canonical face ID and STEP source ID are bound by complete face coverage; retain this architecture.

- `PlanarFaceTessellator.cs`: plane, no holes, 3 or 4 straight edges, convex/winding checks.
- `PlanarSolidTessellator.cs`: closed outer shell, max 64 faces, no inner shell, edge incidence, connectivity and convex/outward checks.
- `GuardedCanonicalGeometryService.cs`: 1 MiB source capture cap, exactly one manifold solid root, closed outer shell, no inner shell, unit admission before mapping, exact source face coverage.
- `MeshSnapshot.cs`: at most 4096 positions / 8192 triangles in prototype. FaceIndices retained; neutral double data; M11 renderer local-origin conversion remains open. These are prototype bounds, not product capacity budgets.

Thus there are three separately tracked parity gaps: (1) canonical evaluation & tessellation, (2) guarded preview admission, (3) mesh scale/render precision. Do not widen capture or process resources before Worker isolation (DR2-N05), or bypass product gates. Existing preview is still the regression baseline.

## Parity and synchronized development rule

For a scoped capability to be PARITY PASS, prove all of: admitted canonical source identity & topology; exact surface/curve family/trim acceptance; deterministic boundary sampling and shared-edge continuity (no cracks); triangle orientation, face/source coverage, nondegeneracy, and independently checked geometric deviation within an explicitly chosen tolerance appropriate to the fixture and model scale; correct rendered output and negative controls. No partial rendering represented as a complete valid part; no universal capability percentage without a defined fixture denominator. General tessellation belongs outside UI/renderer and must not reparse STEP independently of canon.

Next: **A01-V02 — Evaluator & engine candidate discovery / build-vs-adopt evaluation**. Compare existing canonical evaluation reuse, minimal in-house neutral tessellator, and candidate libraries only on actual contract fit, license/security, deployment/platform, boundary/trim fidelity, deterministic tolerances and performance. No dependency selection now. Spike candidates: T003 cylinder, T101 pocket (inner-boundary case), a verified canonical B-spline fixture; include T001 regression and seam/edge sharing negative controls. Reject a candidate if it cannot preserve canonical identity/shared boundaries without a second source of truth. Set fixture-specific tolerances before implementation; no numerical threshold selected by this static audit.

## Gate

V01 initial inventory and current-path audit complete: eight mapped surface families, four mapped curve families, explicit current preview limits and evidence classification. Full engine evaluation, complete fixture-by-fixture admitted coverage and evaluator inventory remain A01-V02 work. Build justification for a scoped general tessellation spike established by existing explicit reject path; no application implementation authorized by this document. Product NOT READY. M9/M11/DR2-N05/M6–M8/G5 and PV/A1 findings remain open. No production code, workflow or dependency change. #156 stays draft; no merge authorization.
