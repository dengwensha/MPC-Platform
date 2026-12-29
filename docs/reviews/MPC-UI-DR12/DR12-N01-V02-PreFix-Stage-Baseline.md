# DR12-N01-V02 — Pre-fix stage baseline and failure reproduction [VERIFY / HARDEN]

Start `549b524f072beba2006dd5d22176cdc63232a5d0`: docs-only Full Validation 52130361624 PASS, 2298+3 tests; merge `7ca863fd956b964c24253a6f1353bc9974930383` has zero file differences against head. Foundation remains `510d0add6ec2f270a03bc7f33e6d4f4415ed35b0` / draft #156. Renderer and Mesh Transport were not triggered for V01 docs only; previous executable CI evidence is unchanged. V02 does not alter either active oracle, producer, transport, Viewer or fixture. No normal/deviation optimization yet.

## Independent supplemental review input

Owner provided “DR12-N01 Koni sapma denetimi için ispat sözleşmesi ve test matrisi (1).docx”, dated 27 December. First upload contained only title/date; second contains full text. Reviewer reports four old lateral-triangle stage medians and cells (ARM64, not target-hardware evidence):

| Fixture | Deviation ms / cells | Normal ms / cells | Review experiment new cells (each stage) |
|---|---:|---:|---:|
| 45 Z no angle | 24.6 / 62352 | 0.06 / 16 | 16 |
| 45 oblique 10 deg | 23.2 / 49140 | 49.7 / 52668 | 36 |
| 5 Z no angle | 6.4 / 13650 | 0.02 / 10 | 10 |
| 5 oblique 8 deg | 29.6 / 62790 | 671 / 721786 | 46 |

These are independently supplied review results, not our CI measurements; do not assert identical elapsed times or platform-independent cells. Reviewer reported 584 valid scale triangles with original 254 certified, experimental 584 certified; randomized old/new decision contradictions zero, but normal random sampling is not a proof. Normal optimization deserves its own implementation and proof review after deviation; the attribution is to be reproduced with stage-isolated evidence.

Normal proof candidate (for future review, not code): with s = face sense ±1, unit facet f, normalized axis n, w radial, A=(f·n)sin(alpha), threshold t (explicit cos angle or strict zero for no angle), the dot requirement for nonzero w is equivalent to G=s cos(alpha) f·w - K||w|| >= 0 with K=t+sA. For actual nonnegative K, G is concave and its minimum is at a vertex; when K is strictly negative, Cauchy–Schwarz gives a coupled affine lower bound with a fixed certified unit direction. If interval K spans zero, use its nonnegative upper endpoint to construct a conservative concave lower bound. Exact outward enclosures, radial floor, strict absent-angle positivity, no new angle/epsilon, old bound preserved; derive a valid MinFacetDot enclosure (not measured dot), including the no-angle case, before implementation. No assumption that vertex sampling alone proves a general normal field.

## V02 evidence scope

* Four actual source/profile/content-bound meshes. Warmup, then three stage-only samples, alternate order, record raw Stopwatch ticks, frequency, median, total side-triangle cells for deviation, original-profile normal, and diagnostic null-angle normal on the same mesh. Counterfactual null normal is not an alternative acceptance profile; no product timing claim.
* Eight first-side-triangle analytic scale probes (45 degree, h0=1/5/20/50/100, h1=2h0; explicit chord 0.001/0.005/0.01/0.025 as in DR12 table plus 100 endpoint). Independent sagitta upper bound strictly below half budget; known baseline 3 certified and 5 inconclusive with work cap 100000 expected. Warm then 3 measured repetitions of each stage, normal absent-angle. These are positive-nappe triangle probes, not full general solid acceptance. Full P2 matrix (1–85 deg, 0.001–0.1 mm, both poses) belongs to candidate regression, not yet delivered.
* P3 actual 45 Z source, 0.004 mm profile: record source/profile/content, first noncertified lateral triangle, cell count and times, legacy must reject with CONE_AUDIT_DEVIATION. This tighter profile's content/binding must be pinned from actual CI before candidate comparison; it is not one of four existing accepted content identities.
* Separate analytical negative triangle with exact-in-model midpoint sagitta 0.283 mm against 0.025 mm: reject while all three vertices on cone (binary64 residual guards). Reviewer altered full mesh not supplied; do not claim this is its reconstruction. Request exact indices/positions or deterministic recipe to preserve as persistent negative full-mesh evidence.
* 14 additional cases, 358→372, four source-bound records, eight scale records, one tight-source and one adverse triangle record; CI preserves all prior gates and checks timing sample/median structure. No elapsed-time threshold. Diagnostic fixture stage timers exclude import/trim/transport; full comparative performance baseline remains later.

## Candidate sequence and test matrix reconciliation

Before implementation retain the V01 coupled deviation proof; add normal proof as separate stage. P1–P5, N1–N5, B1–B4 and D1 from reviewer matrix remain candidate acceptance items. Specifically preserve full mesh/profile/content/binding hashes for four fixtures and all correct existing Cert/Violation decisions. Reviewer identified four KnownWholeTriangleSagitta cases that assert Cells>1 and one BoundedSubdivisionFailsClosed case tied to old loose bound; candidate must explicitly replace obsolete split-count expectation with actual enclosure and a genuinely unresolved coarse cell (then full violation). Do not silently delete cap/negative checks. A stricter budget alone does not guarantee root inconclusiveness: independently validate that replacement geometry requires subdivision. Scale valid tightened bounds and normal thresholds separately before integrating; test K sign cases, near-axis floor and no useful direction. Compare baseline vs candidate per same input and measured stage (fresh timing cohorts, report runner variation; no acceptance of hardware-performance claim).

YAML parsed, no local .NET SDK/PowerShell available. New CI pending. DR12-N01 High OPEN, DR11-N01/N03 OPEN, G/K HOLD. No new source uncertainty, tolerances, angle defaults or merge authorization.
