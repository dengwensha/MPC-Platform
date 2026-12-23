# MPC-UI-04-A01-V01 — Independent geometry proof contract [VERIFY]

Date: 2026-12-21 (Europe/Istanbul). Start / Reviewed foundation: `7ff61f8aab2760701d4dfe14fbeb2d6cf9ff7efe` (CL06). PR #156 remains draft; main remains `f7f6432c55fbac1ca933c470bcf2915c37d65c47`. Exact-head foundation workflows 50860012306 (Desktop Foundation) and 50860012233 (Full Validation and Real Corpus), both completed/success; validate and desktop-build jobs successful. Reviewed head #179 `609d804` and CL06 merge tree identical. No physical verification transferred. DR09 prototype CONDITIONAL PASS; product HOLD.

## Owner-approved development rule

**Proof before production:** Before implementing a new geometry family or widening its admission, define the independent reference, mathematical acceptance criteria, positive and adversarial controls, evidence format and unsupported cases. Qualify the verifier without the new producer first. The producer may be implemented only after its proof contract and verifier gate pass. No producer-derived expected geometry, tessellation counts, claimed tolerances or renderer image alone may serve as the independent correctness reference. Separate analytic-fixture, actual imported STEP, Worker transport, Viewer and physical evidence; do not promote one evidence class to another. Verify-First and Minimum Intervention remain normative.

## Source-confirmed gap (DR8-N04; not closed)

- `desktop/experiments/MPC.StepMesh.Probe.Tests/IndependentGeometricDeviationOracle.cs`: Sphere uses centered 3D vectors; ZCylinder drops Z, silently presuming a world-Z axis. The extrema over a filled triangle are otherwise reusable. Test project and transport probe share this test-only oracle.
- `IndependentGeometricDeviationOracleTests.cs` and `IndependentNormalVerificationTests.cs` in the same test project explicitly require a Z-aligned cylinder. Normal verification projects onto the XY plane; fixed analytic-normal comparison reserve is test-only, not a machining angle.
- `desktop/experiments/MPC.Mesh.Transport.Probe/ParametricCylinderPayloadAssertions.cs`: decoded cylinder audit calls ZCylinder, checks cap planes by world Z, and has fixture-specific counts and source admission.
- `IndependentTrimCoverage.cs` in the transport probe: Z-based hemisphere, cap/side predicates, circle chord and turn, axial bounds and analytic face orientation. ReferenceTrims admits only T002/T003 footprints and reviewed topology (hemispheres or semicylinder sides and circular caps). Area/edge incidence checks alone cannot establish arbitrary trim or arbitrary topology.
- `ParametricSpherePayloadAssertions.cs` uses the sphere oracle and same trim verifier. Both payload audits remain fixture-bound.

BUILD JUSTIFIED for generalized *prototype verification*, not new product or producer scope. Reuse the existing extrema and topological audits; no extra library, package or core/contract mutation required for the first slice.

## Independent proof contract for first candidate

Bounded family: finite right circular cylinder with two semicylindrical faces and planar circular caps, rigidly rotated and translated from the reference topology, with arbitrary nonzero finite axis direction. Reference comes from independently specified analytic parameters for verifier-only controls, and from independently imported canonical source-face links for later actual STEP evidence. Unsupported topology, inconsistent references, ambiguous seams, nonfinite or degenerate axis/reference values fail closed. Existing allowlists remain unchanged until a separate admission gate.

Let O be a point on the axis, n the normalized axis direction, R > 0, p a vertex, q=p-O, h=q·n, w=q-hn. Supporting-cylinder radial distance is ||w||. Project all three triangle vertices to the transverse plane and find extrema of the norm over the entire filled triangle: maximum at a vertex; minimum at edge/vertex or interior orthogonal projection, including degenerate radial segment/point. Inward=max(0,R-r_min), outward=max(0,r_max-R). Both must be within the independently reconciled explicit chord budget plus only a justified arithmetic comparison reserve. This is mesh-to-supporting-surface distance, not a general bidirectional Hausdorff certificate.

Normal reference = w/||w|| for curved faces and signed cap unit normal for caps, respecting canonical face orientation. Compare supplied normal direction and unit length independently; require strictly positive facet winding, and apply a facet-angle bound only if explicitly supplied by the selected profile. No default angle. DR9-N01 explicit upper ceiling remains an owner decision before product admission; do not infer a ceiling or allow an arbitrary loose profile to qualify manufacture. Minimum selectable machinable radius and the derived tolerance policy remain unchanged and independently reconciled.

Trim: reference axial range derived from canonical caps in h coordinates, transverse half-space from oriented boundary arcs and local frame, cap disk and supporting plane from its true reference; no world-Z assumption. Check vertex membership, both directions of oriented edge incidence, connectedness, expected Euler counts, per-face single oriented boundary cycle for this topology, analytic boundary membership, maximum circle chord deviation, and directed full turn on closed circular boundaries. Signed projected chart areas: semicylinder pi*R*H, circular cap pi*R^2 with admissible chordal annulus lower bound pi*max(0,R-chord)^2, hemisphere 2*pi*R^2 when subsequently generalized. Do not claim this proves arbitrary trimmed surfaces, overlapping chart maps, holes or NURBS.

## Pre-producer qualification controls

Use analytically specified local coordinates; rigid transform is test input, not tessellator output. Start with O=(11,-7,19), n=(2,2,1)/3, u=(2,-1,-2)/3, v=(-1,2,-2)/3 (orthonormal, u cross v=n). Map (x,y,h) to O+x*u+y*v+h*n. Also use baseline Z, translated Z, reversed axis with consistently represented trim, and non-unit input direction for normalization invariance. Independent numeric expectations:

- R=5, chord triangle local (4.99,-sqrt(0.0999),0), (4.99,+sqrt(0.0999),0), (4.99,+sqrt(0.0999),1): inward 0.01 mm and outward 0; rotation/translation invariant. Facet/radial angle acos(4.99/5) (explicit test branch only). Use distinct below/above-boundary controls to avoid a roundoff-dependent binary decision.
- Local (5,0,0), (-5,0,0), (5,0,1): all vertices on cylinder, exact inward 5 mm, outward 0; a vertex-only verifier would falsely pass. Local outward vertex (5.02,0,0) gives outward 0.02 mm. Reject against a 0.01 mm fixture budget. Add projected interior minimum and projected point cases.
- R=5, H=20: analytic semicylinder 100*pi mm^2 and each cap 25*pi mm^2; full side 200*pi mm^2. This finite topology is the later trim qualification target, not a promise of STEP admission.
- Negative controls: wrong reference axis/origin/radius (transverse shift, not equivalent axis-origin displacement along n), zero/nonfinite axis or coordinates; missing/duplicated triangle, flipped winding, wrong normal, axial overflow, crossed seam, cap off-plane or outside disk, wrong face association, missing coverage. For transport mutations recompute content digests and use exact deterministic rejection codes; reject because of geometry, not a stale checksum.
- Explicitly test large-but-bounded translation and numeric cancellation; define supported coordinate range/reserve based on evidence and fail closed outside it, not by silently widening machining tolerance. Analytic fixture numerical comparison reserves must be distinguished from the requested chord and optional facet-angle budgets.

Acceptance evidence for future slices: exact start/reviewed/closing commits; input analytic fixture parameters or STEP SHA256, face ID/ordinal, mesh content SHA256 where applicable, profile values and radius inspection, worst inward/outward and triangle/face, normal/facet extrema, boundary and projected area metrics, negative control outcomes. Keep existing T001/T002/T003, legacy, Viewer, Worker and Full Validation gates.

## Sequencing and boundaries

1. V01 (this record): source audit and proof contract; documentation only. Closure requires confirmed doc-only diff and baseline CI evidence.
2. S01: generalize supporting-cylinder deviation oracle only, retaining Z wrapper and regression tests; qualify analytic positive/negative cases independently before invoking it for decoded data.
3. S02: generalize independent analytic normal and planar cap distance verification, preserve orientation and explicit profile semantics.
4. S03: generalize bounded local-frame trim/coverage, then exercise adversarial controls and existing transport/fixture regressions. Review verifier limits and DR8-N04 disposition explicitly. Not arbitrary topology.
5. Only following proof gate PASS: new independently specified off-axis STEP fixture and bounded producer/admission on a separate slice, then actual Worker and Viewer evidence. Not authorized by this record alone; no new surface types or fixture hashes in admission now.

Parallel thin track Viewer–Worker remains probe-only; no product integration, no memory-mode, diagnostic, renderer-angle-policy or lifecycle changes in A01-V01. DR5-N01, DR7-N03..N06, DR8-N04/N05, PV02-N01/N03, DR9-N01..N05 and all prototype-only qualifications retain DR09 status. DR8-N01 and DR7-N02 remain closed as reviewed. No merge or change to foundation/main, no product gate uplift.
