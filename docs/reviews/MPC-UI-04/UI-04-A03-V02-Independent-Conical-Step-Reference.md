# MPC-UI-04-A03-V02 — Independent conical STEP reference [VERIFY]

Date: 2026-12-23. Start/Reviewed: 36ad43432dbef70ab174dc6408a84b35a7430220.
PR #181 draft; foundation 647a7b7f2d796f29bdb37e657a2b2818707a760c.
S02B exact-head CI: Mesh Transport 51322003412, Renderer 51322003474,
Full 51322003415 all success. Renderer step-mesh 182/182; twenty trim
certificates present. #182 remains frozen at 96a08572. Main unchanged.

## Existing STEP reference, not new admission

Reuse the existing application fixture RU-QuarterCone.step unchanged:
4005 bytes, blob 06191758ce6f8cf2bff50f3471b901917595aa5d,
SHA-256 56A5E3EE6C44C83026708346467B284E20B7BB553C1AF28152524381014E95A2.
Exact path -text protects reviewed bytes across platform checkouts.
Independently derive geometry from STEP entities, not the mesh producer:
root #1000; millimetres/radians; apex origin, +Z axis, semi-angle pi/4;
positive nappe h=1..2 mm, r=1..2 mm, azimuth 0..pi/2.
Faces #801 bottom quarter disk, #802 top, #803 phi=0,
#804 phi=pi/2, #805 lateral cone. Six vertices, nine edges,
five oriented closed faces, no inner loops/shells. Two quarter circles,
seven straight supports. Verify canonical face identities, plane/cone
parameters, vertex/edge incidence and oriented loop cycle independent
of generated mesh. Analytic target areas (mm2): bottom pi/4, top pi,
radial 1.5 each, lateral 3*pi*sqrt(2)/4; volume 7*pi/12 mm3.
Area/volume are reference targets, not measured import/mesh results.

Four tests: exact byte identity and canonical reference; wrong angle
and cap mapping rejection; invalid metre context rejection and different
captured-byte identity; current planar/cylinder/sphere preview paths
reject cone. Explicit renderer workflow gate for 186/186 cases and
one exact reference record. Existing gates unchanged.

No change to canonical mapping, actual fixture bytes, producer,
Worker/hash allowlist, Viewer publication or normal/trim oracles.
Actual Worker process rejection/admission and conical producer evidence
remain separate follow-up gates. One analytic STEP fixture is not
general conical STEP support; 5-degree analytic mesh is not a STEP
reference yet. Exact-head CI for V02 pending; no local .NET or physical
test performed. PV03 remains mandatory before torus. Product HOLD.

## V02-FIX01 — source fingerprint audit reconciliation

Reviewed failing head: 61dc4f153b6ef1c6ed6fcadfd1fdd16a34c0fe06.
Renderer run 51324567771: step-mesh job 158556044840 passed 186/186
and exact CONICAL_STEP_REFERENCE_PASS. Full 51324567740 and Mesh
Transport 51324567651 succeeded. Both source-fingerprint-audit jobs
(158556045040 Windows, 158556045121 Ubuntu) rejected the new exact-path
-text policy as an unexpected other-fixture attribute; renderer was
skipped. Root cause: V02 omitted the corresponding inventory audit entry.
Extend the reviewed test-only source audit with exact cone Git blob,
4005 bytes, SHA-256, LF-only, checkout equality, attributes, test pin
and no Viewer pin; record identity in the cross-platform artifact.
Only explicitly checked cone path joins existing reviewed paths.
Keep 21/21 inventory, all other attribute checks and 186/186 cases.
No geometry/test/fixture/production mutation. FIX01 exact-head CI pending.
