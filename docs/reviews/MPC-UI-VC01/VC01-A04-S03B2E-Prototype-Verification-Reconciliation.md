# VC01-A04-S03B2E — Prototype verification reconciliation [VERIFY]

Date: 2026-12-27 (Europe/Istanbul). PR #183, `feature/MPC-UI-VC01-common-verification`, exact reviewed head `a8d987a4bec67a2770167c850087434e3d4f40c7`. Foundation PR #156 remains draft at `6c46595445ecbf11b25cbde0e2cfc63bf5b131eb`. Scope: reconcile evidence and explicit remaining gates; no executable changes, no merge.

## Exact-head evidence

Renderer [52118647236](https://github.com/dengwensha/MPC-Platform/actions/runs/52118647236), Mesh Transport [52118647260](https://github.com/dengwensha/MPC-Platform/actions/runs/52118647260), Full Validation [52118647234](https://github.com/dengwensha/MPC-Platform/actions/runs/52118647234): all completed successfully. Tested merge `f0ada64467c75e3bcbc8cc7630478dd2445d2a93` has zero changed files relative to reviewed head. Renderer step-mesh job 161158122828: 358/358 isolated cases, no failures; mesh-contract job 161158122928: 65/65; validate job 161158122830: 2298/2298 core regression plus 3/3 targeted. Viewer/Worker integration job 161158122926 successful (software CI, not new physical GPU evidence). Prior failures and PV03 scope are not erased.

| Layer | Exact-head evidence | Scope / limitation |
|---|---|---|
| Common support reference | 7 sources, 30 faces; manifest 71F893A8DBC325CAC82206D0184B028B67BD472DABCA7AC9D7FA47C22566BF22 | Support-only; no universal trim claim |
| Directed actual trim | 4 cone STEP sources, 20 faces, 36 edges, 24 vertices; manifest 381199306E4992972DB2A4DF42A1FB61458D76EA622F2741DAF5E741B35B5184 | Exact captured bytes and identities, not exact geometric closure |
| Source/chart correspondence | 4 outward 128-bit enclosures, 4 continuous charts, vertex support residuals bounded | Diagnostic bounds, not manufacturing acceptance |
| Welded topology | 4 closed oriented shells, 20 disks, 36 boundary chains | Combinatorial; embeddedness separately proved |
| Finite projected domains | 36 chains | Projected finite domain order and endpoint bounds |
| Continuous projected coverage | 20 own-polygon certificates | Own polygon, not exact analytical trim |
| Closed analytic boundary bands | 20 bands, 36 reference edges | Inside/outside agreement outside certified projected boundary band; not a full world-space bidirectional metric certificate |
| Raw STEP trim support | 16 planes, 28 lines, 8 arcs, 4 strictly positive upper-circle radius gaps | Exact raw mismatch proved, not healed/accepted |
| World triangle compatibility | 8316 exact unordered pairs, 136 cross-face shared edges; 4 embedded meshes | Piecewise-linear mesh embeddedness, not exact raw B-Rep closure |

## World pair reconciliation

| Source prefix | T | Pairs | Same face | Cross face | Disjoint | Shared vertex | Shared edge | Cross-face shared edge |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 56A5E3EE (45 Z) | 36 | 630 | 178 | 452 | 408 | 168 | 54 | 23 |
| 71BB7572 (45 oblique) | 76 | 2850 | 938 | 1912 | 2178 | 558 | 114 | 43 |
| 00D90535 (5 Z) | 24 | 276 | 67 | 209 | 150 | 90 | 36 | 17 |
| 504BCF27 (5 oblique) | 96 | 4560 | 1543 | 3017 | 3588 | 828 | 144 | 53 |
| Total | 232 | 8316 | 2726 | 5590 | 6324 | 1644 | 348 | 136 |

Every pair category reconciles with T(T-1)/2 and edge incidence 3T/2 per source. These are within each separate mesh, not pairwise comparisons between different meshes. No unexpected intersection was found under the independent exact oracle. The common simplex certificate is independent of the producer's ordering; changed order and alternative projected triangulation tests are not proof of all possible producers.

## Observed scale, not acceptance policy

Rounded explanatory values in mm, converted from exact CI integer enclosures with scale 2^128. The positive lower and upper bounds, not the displayed rounded values, constitute the proof.

| Source | Raw upper-radius gap (approx.) | Arc boundary bound (approx.) | Side chart band (approx.) | Explicit fixture chord budget |
|---|---:|---:|---:|---:|
| 45 Z | 1.923132169e-17 | 0.009630547 | 0.019261093 | 0.025 |
| 45 oblique | 2.635897988e-15 | 0.001903557 | 0.003807114 | 0.025 |
| 5 Z | 2.661259856e-18 | 0.002154261 | 0.004308523 | 0.005 |
| 5 oblique | 2.359643626e-16 | 0.000102008 | 0.000204016 | 0.005 |

The raw gaps cannot be rounded to zero for an exact identity claim. The explicit chord budget is not a raw import healing tolerance. The side chart band is in the projected chart, not a measured physical surface distance. No hidden default angle, no new length tolerance, no acceptance of arbitrary STEP input.

## Disposition and next decision

* **Prototype evidence:** PASS for all four actual immutable mesh topologies and embedding, projected-domain and analytical boundary band certificates; CI exact-head PASS. This is a verification substage, not independent Senior Review acceptance.
* **New trim certification:** INCONCLUSIVE for 4/4; zero newly certified raw trims. DR11-N03 remains OPEN (legacy admission remains triangulation dependent; new test-side pieces are not a replacement runtime path). DR11-N01 and other prior findings are not silently closed.
* **Product:** HOLD. Common contract/support manifest do not yet imply a single active payload, Viewer acceptance path or generalized production Worker. No new physical candidate GPU test, torus producer or merge.
* **Owner-approved policy (2026-12-27):** keep raw-source inconsistency evidence separate from tessellation and manufacturability budgets. Fail closed: exact closure where proved, otherwise explicitly declared and approved source-specific import uncertainty with separately certified bounds and traceable reference reconciliation; absent authority, remain INCONCLUSIVE. Approval is of the method, not a numeric tolerance, current raw-trim admission or automatic healing. A future proof must define how source residual, reference construction and mesh metric compose across all faces, with no implicit machining-radius or angle default.
* **Next:** independent Senior Review of proof scope, remaining oracle migration, the performance gate below and exact-head architecture map (update if changed). Only then decide next implementation scope. Preserve the existing foundation/draft restrictions.

No production files, workflow gates or fixtures changed in this reconciliation. The reviewed executable tree is the one above; a documentation-only delivery requires exact-head CI verification and is not called CLOSED before it.

## Owner-approved performance gate — mandatory before runtime admission

Reconciliation delivery `5a6d677ce25e5ed2c70f4486f9f69be2770d2a83`: Renderer 52119582331, Mesh Transport 52119582356, Full Validation 52119582353 all PASS; tested merge `b9ddcaef5a62e5f0258774dd2f66467c38846477` has no changed files against that head. Logs reconfirm 358/358 isolated (job 161161080554), 65/65 contract (161161080456), 2298 core +3 targeted (161161080607), 8316 world pairs and four raw noncoincidences. No production change in this evidence delivery.

The full exact pair oracle is test-side, with an explicit bounded scope (at most 256 triangles); its quadratic growth is not an approved production design. A 100000-triangle mesh would have 4999950000 unordered pairs. Keep expensive independent proof in test/CI until a separately justified bounded runtime implementation and measured acceptance exist. No unbounded pair scan or repeated geometric proof on Viewer pan/zoom/orbit. Runtime admission must remain fail-closed, not merely fast. Do not confuse successful correctness CI, B6 controlled profiling, or historical single-device PV evidence with the new performance acceptance gate.

| Measurement | Required comparison before acceptance |
|---|---|
| Input/read, import, validation, mesh generation, Worker transport | Independently attributable stage timings and end-to-end cold/warm latency; compare baseline/candidate on identical source/profile, release configuration and controlled hardware |
| Throughput and latency | Representative small, medium, large and high-density meshes; repeated runs, p50/p95 or justified equivalent; characterize baseline variation and predeclare acceptance budgets before candidate evaluation |
| CPU and memory | CPU time and peak private bytes/working set, existing resource guards and scaling, explicit failure/cancellation behavior |
| Interactive Viewer | Frame time and interaction latency (pan/zoom/orbit) on real hardware, no verification triggered by camera motion; retain existing software CI evidence separately |
| Geometry and identity | Same required decisions, failure semantics and source/profile/content integrity; no tolerance relaxation to obtain speed |

Acceptance: no measurable regression outside predeclared baseline variation and approved resource budgets; if inconclusive, HOLD pending evidence. No universal millisecond/FPS or percentage threshold is approved by this record. Minimum Working System → Measure → Optimize → Re-measure. A broad phase (e.g. BVH) or reuse of evidence is only a future option when justified by measurements and independently verified; reuse must bind source, profile, mesh content, policy and verifier version and invalidate on mismatch. No active cache, spatial index or production validator is introduced here.

## Senior Review delta instructions (DR12 candidate)

Review the final exact head of draft PR #183 against foundation `6c46595445ecbf11b25cbde0e2cfc63bf5b131eb`. Verify all required CI runs and merge-equivalent tree; read actual test/contract/workflow code, not only this document. Keep the reviewer read-only. Separately assess (1) common verification/reference contracts and dependency direction, (2) independent actual source/trim proofs and arithmetic, including negative examples, continuous coverage restrictions and raw noncoincidence, (3) triangulation independence and remaining DR11-N03 in active admission, (4) Viewer/Worker integration and product/prototype boundary, (5) approved source-uncertainty policy and mandatory runtime performance/physical-validation gate; identify current evidence versus unmeasured goals. Reconcile every earlier open finding; do not close it based on a prototype-only fixture/test-path result. Update exact-head code map if project/dependency, linked source, contract, Worker/transport, admission or test boundaries changed; otherwise explicitly attest no material map change. Report independent gates for prototype, next geometry, foundation merge and product; no Torus producer, new product admission or merge authorization implied. Product HOLD, DR11-N03 OPEN, new trim INCONCLUSIVE (4/4).

Start/Reviewed for decision record: `5a6d677ce25e5ed2c70f4486f9f69be2770d2a83`; branch `feature/MPC-UI-VC01-common-verification`; date 2026-12-27 Europe/Istanbul. Closing delivery SHA to be recorded in PR; document-only CI and Senior Review pending.
