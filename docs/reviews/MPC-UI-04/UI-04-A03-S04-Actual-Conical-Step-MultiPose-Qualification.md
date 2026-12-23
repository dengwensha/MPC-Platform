# MPC-UI-04-A03-S04 — Actual conical STEP multi-pose qualification [VERIFY]

Date: 2026-12-23. Start/Reviewed: b435e5c582339b3864bda6b5a1320e60d0b28ca9.
PR #181 draft; foundation 647a7b7f2d796f29bdb37e657a2b2818707a760c.
S03 exact-head Renderer 51334037536, Mesh Transport 51334037512,
Full 51334037564 all passed. Step mesh job 158588257521 confirmed 190/190,
36/76 triangles, both producer certificates and ten face certificates.

## Reference design before mesh generation

Three new test-only STEP sources derived from reviewed quarter-frustum
topology; no changes to original. Same #1000 root, #805 conical face,
#801/#802 caps and #803/#804 radial sides, six vertices and nine edges.
Positive h0=1, h1=2; r(h)=h*tan(alpha), alpha 45 or 5 degrees.
For pose 1, U=(2,-1,2)/3, V=(2,2,-1)/3, N=(-1,2,2)/3,
apex (11,-7,19); for pose 0 use standard axes and apex origin.
Rewrite only geometric records (coordinates, directions, vector lengths,
circle radii, cone radius and semi-angle) and filename, with 17-digit
round-trip numeric representation. Topology records and units unchanged.

| File | Bytes | SHA-256 |
|---|---:|---|
| RU-QuarterCone-45-Oblique.step | 5039 | 71BB757278C22B7D9B116EE15037B7B53EEB8665BC673025514DF3FFC7A87937 |
| RU-QuarterCone-5-Z.step | 4216 | 00D90535E2230FA5222C80D5196E70C191EF20AC3C5E709B39B67F73446375D0 |
| RU-QuarterCone-5-Oblique.step | 5046 | 504BCF27AA85D1F3A44B7E0114D97D772C18C019812D44AA34288690D1F0983B |

Independent test derives vertices, canonical cone, oriented planes,
directed trim loops, circle/line supports and edge incidence before
calling producer. No mesh-generated reference. Three separate import
tests plus six producer cases (absent and explicit angle). Chord test
budgets 0.025 mm (45 deg), 0.005 mm (5 deg). Explicit test angles 10/8
degrees respectively; absent has no angular setting. These are
verification inputs, NOT defaults, machining approval or a rule that
a 5-degree draft can tolerate an 8-degree error. For each chord-only 5-degree
mesh, also require the independent normal oracle to reject that same coarse
mesh under an explicit tighter 4-degree limit (no silent acceptance).
Smaller tolerances may
need further work-cap qualification; no product angle ceiling set.
Use prior independent supporting-cone whole-triangle certificate,
continuous normal certificate, oriented plane membership/winding and
trim/topology oracle. Bind exact source hash, profile hash, content hash
and five source-role records per produced mesh. Re-import separately;
canonical GUID associations never reused across imports.

Nine new cases -> 199 isolated; three reference records, six mesh
records and thirty face records. Source audit increases from 21 to 24
only for three individually hash-pinned, exact-path -text files;
all prior checks preserved. No change to producer or Worker/Viewer
admission, transport contract, canonical mapper, main, or foundation.
#182 frozen; #156 draft. Exact-head CI pending; no local .NET or physical
test. Product HOLD; PV03 mandatory before torus.

## S04-FIX01 — xUnit analyzer compliance

Reviewed head b3793c68b72974dfca9056ae1b3e090601abc065.
Renderer 51337071919: step-mesh 158598582281 and source audits
158598582633 (Windows), 158598582836 (Ubuntu) failed at xUnit2012,
ConicalMultiPoseTests.cs:113. Both source audits had already emitted
all three variant hashes and STEP_FIXTURE_INVENTORY_PASS 24/24.
Mesh Transport 51337071741 succeeded. Full 51337071752 was still running
when checked. Replace Assert.True(Range.Any(predicate)) with the
equivalent Assert.Contains(Range,predicate) for directed cyclic loop
matching. Preserve the identical predicate, all fixture bytes,
strict analyzers, test count 199, and every proof acceptance condition.
No new mesh test result was available from the failed build.
FIX01 exact-head CI pending; no local .NET build/physical test.
