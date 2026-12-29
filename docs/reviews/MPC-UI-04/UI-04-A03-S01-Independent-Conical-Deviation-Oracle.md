# MPC-UI-04-A03-S01 — Independent conical deviation oracle [NEW BUILD]

Date: 2026-12-23. Start: c0c8f163e0373a31ce75607b568efb5232d65d68 (parked V01).
Reviewed: 96a085722be19765aaf7cf8509d2c134eb09e299 (#182 frozen DR11 candidate);
reconciled tree: e33d656348e60766f3a470225ebb9bb1daf96a71 (#181 plus V01).
The #182 tree and V01 document are the only reconciliation inputs. No foundation
or main merge. #181 remains draft and stacked; no independent review claim.
Exact prior CI 51081021031, 51081021105, 51081021164 all success, 154/154
isolated tests, 2298/2298 core tests; tested merge tree equals #182 head tree.

## New Build Gate

Existing verifier has sphere/cylinder/plane residuals only; cone radius varies
with height. Independent supporting-surface certificate justified by V01.
No cone producer, normal/trim validator, STEP admission or transport change.

For a supplied finite positive axis and semi-angle, project to the axial
height h and transverse vector w. The signed perpendicular distance to the
positive nappe is d=|w| cos(alpha)-h sin(alpha). Positive axial height is
required throughout. The maximum lies at a vertex by convexity. A lower
bound on each subtriangle is r_lower*cos(alpha)-h_upper*sin(alpha).
The closest transverse hull point is either zero, a vertex or a segment
minimum. Rather than trusting the nominal floating-point closest point,
construct a candidate direction from segment minima and certify the norm
lower bound by the minimum dot with ALL three projected vertices, clamped
to zero. A poor candidate only weakens the lower bound; it cannot create an
optimistic certificate. When insufficient subdivide into four subtriangles.
This is a conservative certificate for the exact extrema, not a claimed
exact minimum or sample-only verifier.

Use closed binary64 intervals with each arithmetic endpoint outward by
one adjacent representable value (IEEE-754 basic operations and sqrt).
Normalize axis and support direction by intervals. Sin/cos use 16-term
alternating Taylor sums plus first omitted term enclosure over (0, pi/2),
not a platform library's unspecified trig error. Include local projection,
subdivision interpolation and support dot rounding in the enclosure.
Only certify if the entire interval is inside the exact supplied chord.
Vertex witness interval entirely beyond the budget proves violation;
otherwise cap exhaustion or arithmetic ambiguity returns Inconclusive.
Coordinates bounded to +/-1e6 mm, maximum depth 18, maximum 100000 visited
cells; caller may choose smaller caps, never larger. Invalid/nonpositive
parameters, nonpositive axial height and degenerate triangles reject.
Bounds are test-domain/resource limits, not default machining tolerances.

## Acceptance

Independent 45 and 5 degree geometric semi-angle fixtures, each in world-Z
and rational oblique frame translated by 900000 mm. Three on-surface vertices
at heights 1 and 2; upper chord midpoint is analytic worst inward residual
2*sin(alpha)*(1-cos(pi/12)). Vertex-only validation would miss it. Certify
at 1.2 times this value, reject at 0.8 times it. Also outward vertex, wrong
semi-angle, reversed/negative nappe, apex, degenerate/nonfinite, extreme
axis ambiguity, depth/work exhaustion. Eight new isolated tests; preserve
154 existing, exact total 162; require four structured evidence records.
No implicit angle or conical machining radius policy. Physical verification,
continuous normal/trim proof and actual STEP reference validation remain
separate gates. DR11 findings, #182 and product HOLD unchanged.
New exact-head CI pending; no local .NET runner used.
