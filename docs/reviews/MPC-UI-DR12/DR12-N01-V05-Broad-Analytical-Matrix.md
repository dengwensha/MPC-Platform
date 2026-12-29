# DR12-N01-V05 — Broad analytical verification matrix [VERIFY]

Date: 2026-12-29 (Europe/Istanbul). Start f844f971a75164d7efaee84b7ff59b2b16286b4f; PR #184 draft, Foundation 510d0add6ec2f270a03bc7f33e6d4f4415ed35b0. V04 exact-head Renderer 52134313556, Mesh Transport 52134313563, Full 52134313589 PASS; merge efd3fc17028039db8e51a3fb785be2df40f192d0 identical (zero different files). 372 isolated tests. Both explicit-angle fixture strategies root certified; former adverse test and tight source accepted/rejected as expected.

| 5-degree oblique | V02 | V03 | V04 |
|---|---:|---:|---:|
| Deviation cells | 62790 | 46 | 46 |
| Normal cells | 721786 | 721786 | 46 |
| Deviation median ms | 35.4863 | 0.1314 | 1.2481 |
| Normal median ms | 1050.7173 | 1217.0159 | 2.5900 |

Different CI runs; times are not a target-machine performance guarantee. Cell counts are deterministic evidence. The V04 deviation time differs from V03 despite unchanged deviation code.

## Proof and verification design (before assertions)

Use independently generated positive-nappe triangles, h0={1,5,20,50,100} mm, h1=2h0, semi-angle={1,5,15,45,70,85} degrees, chord={0.001,0.005,0.01,0.025,0.1} mm and two poses (axis Z/origin zero and fixed orthonormal oblique frame with translation). This is a discrete matrix, not a claim over all possible geometry. Select an integer number of quarter-circle segments so the mid-ray affine support yields inward sag bound S=2h0 sin(alpha)(1-cos(delta/2)) strictly below half the chord. Convexity provides upper bound zero at exact reference vertices. A high-edge midpoint on another triangle attains -S, so a budget 0.8S must be rejected; at a one-cell cap its vertices alone cannot demonstrate the interior violation. The outward face plane in centered azimuth coordinates is x=h tan(alpha)cos(delta/2). Its minimum analytic facet dot is (cos(alpha)cos(delta/2)+k sin(alpha))/sqrt(1+k^2), k=tan(alpha)cos(delta/2). A limit slightly greater than the corresponding angle is analytically valid; 0.75 times that angle is invalid. The limits are test inputs only, not product defaults. Each positive deviation and explicit/null normal call must certify at one cell. Each adverse deviation and normal call must prove violation, and capped deviation must remain inconclusive.

60 xUnit rows each covering 5 chords = 300 combinations, plus 300 adverse deviation and 300 adverse normal (and 300 capped negative controls). The CI gate verifies every angle/scale/pose/chord identity and analytic margin plus exact test count 432. Existing 372 cases, source hashes, policies and production paths unchanged. No new surface, no runtime instrumentation or changes to active oracles. Exact reviewer-altered complete mesh still not supplied: analytical controls do not close that evidence gap. DR12-N01 remains open until independent review and exact negative disposition; product/performance HOLD.
