# MPC-UI-04-A03-S03 — Bounded canonical conical producer [NEW BUILD]

Date: 2026-12-23. Start/Reviewed: 7dbd06f5e9857f5ebbcd8fa9f1f4022fad7e8a9b.
PR #181 draft; foundation 647a7b7f2d796f29bdb37e657a2b2818707a760c.
V03 exact-head CI: Mesh Transport 51331220269, Renderer 51331220211,
Full 51331220256 success. Transport 158578649196 emitted both operation
2/3 CONICAL_ADMISSION_REJECT_PASS records (terminal, no publication,
readmission, cleanup). STEP mesh 158578649104: 186/186 plus exact source
reference. BUILD JUSTIFIED: V01/S01/S02A/S02B independently defined and
verified supporting cone, normals and trim; V02 actual STEP and V03
Worker rejection verified. Neither existing cylinder/sphere nor planar
producer implements closed positive quarter-frustum.

## Narrow headless producer

One canonical forward cone face, four forward planar faces, closed single
shell, no inner loops. Derive apex/axis/semi-angle and two positive heights,
section radii from canonical circles and seam from directed start vertex.
Check two quarter circles, seven straight supports, six unique canonical
vertices, nine opposed double edge uses, face roles and oriented trim
cycles, plane normals/membership. Reject rather than heal or widen scope.
Generate paired rings once; use same coordinates along cap and lateral
boundaries with face-local normals. Side two triangles per ring interval,
quarter disk fans, radial quads. Check positive signed winding, exact
opposed mesh incidence and Euler characteristic. No provenance.
Upper section controls conservative sagitta: 2*r1*sin(delta/4)^2 with
half chord budget and 1e-8 comparison reserve. Caller-supplied explicit
angle refines with delta <= angle/2; no default angle. 512 interval cap
within existing MeshSnapshot bounds, cancellation and fail-closed limits.
Minimum machinable radius never substitutes for actual section radii.
No threshold classification/schema for varying cone radius decided here.

## Independent acceptance

Actual exact RU quarter-cone STEP input, separate independent import,
fixed source IDs role order #805 #801 #802 #803 #804; separate GUIDs.
Test no angle and explicit 10-degree angle with caller 0.025 mm chord
(test parameters only; not defaults). Existing supporting-cone whole
triangle and continuous normal oracles for every lateral triangle;
constant planar membership, normal and winding checks on four other faces;
independent trim topology and five analytic areas. Record two profile
and ordered-content identities and five face certificates each.
Minimum-selected-radius changes no geometry; wrong family, tight chord,
segment-cap and cancellation tests. Four new cases -> 190 isolated cases.
No existing proof or CI gate removed. Source audit 21/21 unchanged.

Only one Z-axis real fixture qualified; off-axis orientation implemented
using canonical frame but not yet tested on actual transformed cone.
5-degree test remains analytic-only. No Worker selection, transport
schema, Viewer path, STEP admission, product/physical proof or merge.
#182 frozen; #156 draft; main unchanged. Exact-head CI pending; no local
.NET build/runtime or physical validation. PV03 required before torus.
