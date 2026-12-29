# MPC-UI-02-A02-S07 — Multiple inner contours (headless)
2026-12-20 | NEW BUILD | BUILD JUSTIFIED

Start 6d5aff4fcac51089a9e4482b3629325f04b0503f. S06 CI merge 1f15c0d2e8f44c0f6e078a511cd972ce707760f8: zero file differences, runs 50632567934 and 50632568014, 8/8 jobs, 29/29 isolated, 2298/2298 full regression, Release 0 warnings.

## Scope and evidence
T103 source has 26 planar faces; #407 has three 15 x 15 inner bounds and outer 90 x 70, #451 one inner bound. Existing one-hole cap blocks it. Independent STEP boundary sums: 120 face-local vertices, 76 triangles (20 on #407, 8 on #451 and 48 on other faces), 29100 mm² area, 107125 mm³ signed volume (100 x 80 x 20 minus 90 x 70 x 10 plus three 15 x 15 x 15 islands). Floor area 5625 mm².

Extend the existing bounded chord algorithm to maximum three strictly disjoint inner contours, preserve original index ordering, 32 total vertices, winding-independent numeric path, canonical direction checks, exact edge incidence, area agreement and cancellation. Reject overlapping/touching/nested holes and excess cap; no healing. Independent orthogonal grid excludes all holes and compares measured area/volume. No new dependencies, Core/Worker/Viewer/renderer changes. T103 remains rejected in current Viewer path; headless experiment only. Not a general trimmed curved surface engine.

## Acceptance
33/33 isolated mesh cases including synthetic multi-hole clipping/nonoverlap and negative controls; real #407 clipping excludes all three island footprints; whole T103 guarded orthogonal route with complete source mapping, original vertices, 76 triangles, directed closed mesh and matching area/volume; repeated geometry hash equal. Prior T001/T101, T003 negative, source and full regression unchanged. New CI pending; no physical claim. No merge or product gate change; #175 draft against #156 foundation. Next: controlled Viewer integration, then curved surface tessellation.
