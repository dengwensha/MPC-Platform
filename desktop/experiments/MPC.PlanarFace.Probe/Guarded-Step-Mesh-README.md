# MPC-UI-02-A07-S02 — Guarded T001 STEP mesh bridge (experiment only)

Date 2026-12-18 Europe/Istanbul. [NEW BUILD].
Start / reviewed renderer branch: 3c65a12829ba9afb24bc2094017c0574cba8eeb8
(CI 50277082645 PASS). Core proof: PR #158, exact-head
3a96e1364ac4216a25573a5c347a6778b1db417a, full validation run
50277887896 PASS, build 0/0, 2284/2284 total tests, application 548/548
(previous exact Core baseline 536/536, +12 guarded proof cases).
No production merge or source-pin change.

## Gate decision

BUILD JUSTIFIED for a **test-only** actual CAD-to-mesh handoff: the guard proof
passes but no admitted real STEP mesh exists yet. The production STEP import
boundary is hash-pinned, so defer public operation changes to independent
review. The existing net8 Application test friend assembly is used only
for the experiment. Bring across the exact verified proof test from #158
with one new integration case and link (not copy or rewrite) the three existing
renderer-neutral mesh/tessellator source files on this branch. No net8->net10
project reference or new friend access; source links compile solely in the
test binary. Existing application source, guard, Worker, SDK, package graph
and three renderer CI jobs unchanged. No separate production import service.

## Acceptance

Run actual capture/guard/map/assembly and reference identity join from the
previous proof; call unchanged bounded planar solid tessellator on that same
canonical Solid. The old algorithm tags its synthetic output unitless; only
this fixture-specific test after successful guard rewraps identical arrays
with the admitted millimetre declaration. No scaling, coordinate rounding,
replacement geometry, force-flipped normals or tolerance changes.
Expected T001: 24 render positions, 12 outward triangles, 36 indices,
six canonical/source face identity records (2 triangles each), per-triangle
source membership, correct face-oriented normals, nominal bounds
[-50,-40,0] to [50,40,20], area 23200 mm^2, signed volume 160000 mm^3.
Failure means stop and investigate; no assumption that actual STEP winding
or topology will fit synthetic restrictions.

New Windows 'step-mesh' job builds and runs all Application tests on pinned
net8 (including 12 proof cases plus one integration case); existing three
jobs unchanged. Only after all mesh assertions, optional CI output
t001-step-mesh.json records exact source SHA256, selected root, mesh revision,
frame/unit, arrays, ordinal-to-STEP-face mapping and measured metrics.
Job verifies actual fixture hash, bounded expected counts and writes JSON
SHA256 sidecar. Artifact uploaded only on successful job. This JSON is
a test evidence format, not a public or security-certified transport.
No physical measurement or machine-ready qualification. A subsequent isolated
renderer consumer must validate artifact and preserve positive/hidden pixel
evidence. Public guarded Application handoff/pin review and production
renderer distribution/maintenance/physical GPU admission remain HOLD.
