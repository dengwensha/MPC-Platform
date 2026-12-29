# MPC-UI-DR12-N01-V01 — Coupled cone residual proof and exit gates [VERIFY]

Date: 2026-12-27 (Europe/Istanbul). Foundation start `510d0add6ec2f270a03bc7f33e6d4f4415ed35b0`, PR #156 draft, main `f7f6432c55fbac1ca933c470bcf2915c37d65c47` unchanged. CL09 merge of #183 reviewed `932664c5e62279d381d043dc3124c6e0f6367c68`; both commits resolve to tree `719f7f556d4440bf11162d40b2708db58a387e4f` (GitHub tree reconstruction with an unchanged existing blob, no ref changes, and zero changed files in comparison). Foundation Desktop 52124490359 and Full Validation 52124490300 PASS; 2298/2298 regression and 3/3 targeted cases. DR12 CONDITIONAL PASS prototype only; G performance FAIL/HOLD, K product HOLD. DR12-N01 High remains open.

## Verify-first: active implementation and root cause

Mesh.Transport.Probe compiles `MPC.StepMesh.Probe.Tests/IndependentConicalDeviationOracle.cs` and `IndependentConicalNormalOracle.cs` as linked source. `IndependentConicalReferenceAudit.Verify` invokes `Certify` then `CertifyNormals` for each conical side triangle; plane checks and trim remain separate. The current deviation lower bound subtracts maximum height from minimum radial norm independently; these extrema need not occur at the same point. DR12 independently reported valid small-chord/larger-cone rejections, including h0=5 mm, chord=0.01 mm (100000-cell cap), and a potential tighter support bound. The 697 ms 5-degree oblique audit vs 5.8 ms 5-degree Z without explicit angle are reviewer ARM64 measurements, not same-input isolation. Normal-cost attribution is a hypothesis, not proven. Measure the two stages separately before and after any deviation change.

## Proof before implementation

Scope: nondegenerate filled triangle on the positive nappe, exact binary input, normalized cone axis n, apex o, semi-angle alpha strictly between 0 and pi/2, and explicit positive chord budget e. Let q=p-o, h=q·n, w=q-hn. The signed supporting-cone residual is

    F(p) = cos(alpha) ||w(p)|| - sin(alpha) h(p).

h and w are affine in p. F is convex because cos(alpha)>0. For every p in the triangle, F(p) <= max_i F(v_i) by convexity, where v_i are its three vertices. Existing outward vertex residual intervals give a certified upper bound.

For any single fixed d with ||d||<=1, Cauchy-Schwarz gives w·d<=||w|| pointwise. Because cos(alpha)>0,

    F(p) >= L_d(p) = cos(alpha) (w(p)·d) - sin(alpha) h(p).

L_d is affine in p; hence L_d(p)>=min_i L_d(v_i) on the entire closed triangle. Unlike the old independent-extrema bound, both height and radial terms for each vertex are coupled in the same expression. This bound does not assume F's minimum is attained at a vertex. The support-vector selection is only a heuristic: choose a nominal radial candidate (e.g. closest point among edge candidates) then normalize its exact finite binary components via the existing outward interval routine, enclosing the mathematically exact unit vector. The same mathematical d is used for all three vertices of that cell; interval endpoints enclose each vertex affine expression. If the direction cannot be certified, use the existing conservative bound or d=0; do not round an interval endpoint to an assumed unit direction. The minimum of the three lower interval endpoints is a conservative lower bound. Taking the maximum of two independently certified lower bounds (old and coupled) remains valid. Never use the nominal floating calculation as a certificate.

Continue existing fail-closed subdivision/depth/cell rules, point-witness strict violation tests, positive nappe, degeneracy and numeric guards. Certification only when both outward bounds lie in [-e,+e]; inconclusive when not proved. No tolerance, angle or budget expansion, no change to normal/trim/topology semantics, no product widening. A tighter lower bound may convert previously budget-limited valid INCONCLUSIVE results to CERTIFIED; preserve all correct accepted and rejected classifications. A suspected out-of-budget mesh is not accepted because a lower bound alone is inconclusive.

## N01 staging and required exit evidence

1. Baseline before mutation: record source/fixture and content hashes, explicit profile/null angle, stage timing and total/per-triangle visited cells separately for deviation and normal certificates, with outcomes; control JIT/warmup, same Release machine and input. Report trim/import/transport separately when measured, never infer normal cost from different poses/profiles. Existing fixture audit log/hash binding semantics unchanged. Test-only diagnostic probes or explicit non-admission measurement harness permitted; no new hidden tolerance.
2. With the same independently constructed, reviewed inputs, sweep positive cone h0 and chord budgets across 1–100 mm including DR12's 1, 5, 20, 50 mm cases, 100 mm endpoint; h1=2*h0 for comparable profiles and include tight/loose chord cases (0.001, 0.005, 0.01, 0.025 mm where applicable). Clearly distinguish analytically valid meshes from out-of-budget/degenerate/wrong-nappe cases; select sample density so expected validity is established independently rather than inferred from producer or the candidate. Include both 5 and 45 degree semi-angles and oblique/Z pose as practical.
3. Regression: preserve existing valid accepts/rejects; retain all existing CI gates; independently verify tighter bound (including adverse supporting direction, near-axis/rounding, vertex-equal but interior deviation, wrong winding/normal, budget-boundary cases). The DR12 long side fan with approximately 0.283 mm deviation against 0.025 mm chord must remain rejected by active deviation. Obtain or deterministically reconstruct and document the precise negative mesh construction and hash before claiming exact reproduction; a different negative case is not the reviewed fixture. Preserve it later in common mandatory acceptance regression.
4. Compare baseline and candidate deviation/normal cells and elapsed time per same input and profile; no claimed speedup from cell ratio alone; normal optimization is separate if measurements justify it. No silent test count/CI threshold removal. Exact-head full CI, review of coupled proof and recorded valid scale sweep required for N01 disposition. This is not the product performance acceptance gate.
5. Product performance remains HOLD until stage-based baseline and candidate, source/resource caps and real GPU evidence pass the owner-approved gates.

## Revised owner roadmap (27 December)

| Order | Scope | Added gate |
|---|---|---|
| 1 | CL09 | Tree 719f7f55 verified, Foundation CI 2/2 PASS |
| 2 | DR12-N01 | Proof first; independent deviation and normal time/cells; valid 1–100 mm sweep, invalid mesh rejection |
| 3 | Performance baseline | Initial actual GPU measurement, N05 source/memory/mesh limits, N06 camera verification counter = 0; representative workload and owner-approved budgets before candidate gate |
| 4 | Policies (7a moved before aggregator) | Source uncertainty authority, tolerance composition, absent-angle mesh policy; no automatic file declaration acceptance, no default angle, no numeric threshold approved here |
| 5 | Common Verification Aggregator | Mandatory deviation + normal + trim + topology; DR12-N04 platform hash identity decision/verification; persistent 0.283 mm adverse mesh negative; DR12-N02/N03 |
| 6 | Active Trim Migration | Old/new in parallel before switching, disagreement evidence, valid alternative triangulations and invalid cases; DR11-N03 open until active path proved |
| 7 | Cylinder & Sphere | Periodic/seamed topology and reuse of one active admission path with no new operation or payload; DR11-N01 may close only with evidence |
| 8 | Torus & Fillet | Proof contract can prepare in parallel; producer waits for above integration gates; first representative real mixed-geometry part in this step |
| 9 | Physical validation | Full candidate-specific hardware test, exact SHA and actual GPU metrics |

No DR finding is closed merely by this plan/proof. No runtime code change, threshold decision, product/physical claim, fixture mutation, Foundation/main mutation or merge authorization. Branch for N01 only; independent review of proof and implementation required. Next baseline instrumentation/reproduction before changing the deviation implementation.
