# MPC-UI-04-A03-S02A — Independent conical normal-field certificate [NEW BUILD]

Date: 2026-12-23. Start/Reviewed: 825fe12ea63d0613cc99f03f550744104059adcf.
Branch: feature/MPC-UI-04-A03-conical-geometry-verification (#181 draft).
S01 FIX01 exact-head Renderer 51312512964, Mesh Transport 51312512950,
Full 51312512971: success. Isolated 162/162; four analytic sagitta certificates,
all 2713 cells, incl. 900000 mm pose and 5 degree geometric semi-angle.
The failed apex negative case was corrected to use noncollinear vertices;
no verification change. #182 DR11 head 96a08572 stays frozen.

## Gate and proof

The positive-nappe residual verifier cannot determine normal correctness.
V01 requires analytic normals, face sense and continuous facet deviation;
a separate normal-only verifier is justified before any producer.
Reuse S01 interval arithmetic/projection and Taylor trig; change its class
to partial only. No normal query/producer inputs. For positive h and r>0,
oriented reference N=s*(cos(alpha)*w/||w||-sin(alpha)*axis), s=+/-1.
Certify supplied vertex vector error <=1e-8 and length-squared error <=1e-10
independently, numerical reserves only, not facet or machining tolerances.

For oriented facet unit f from triangle winding, f·N is continuous wherever
the transverse radius is nonzero. On each subtriangle, f·w is affine and
has vertex extrema, while ||w|| is enclosed below by S01 convex-hull support
and above by maximum vertex norm. Interval division includes either sign
of f·w. Therefore interval f·N encloses all applicable normals, not just
vertices or interpolated supplied normals. Require strictly positive dot
throughout; when an angle is supplied additionally require lower dot >=
upper interval cos(angle). For a proven vertex/subdivision witness beyond
the limit return Violation. MinFacetDot is the global lower dot certificate
on Certified, a violating witness upper dot on angle/winding Violation
(NaN on supplied-normal Violation), and -infinity on Inconclusive.
No explicit angle means winding only plus supplied normal validation, not
an invented angular tolerance. Axis ambiguity (radius <=1e-8), arithmetic,
depth or work limits cannot certify. No product angle ceiling chosen.

## Acceptance

Four independent 45/5 degree semi-angle patches, each world-Z or oblique
large translation; independent facet plane normal and analytic minimum dot.
20 degree explicit test angle (fixture ONLY), absent angle, tighter 0.05 rad
rejection; per-vertex normal errors and certified lower dot recorded.
Reversed face and incorrect supplied unit length/direction rejected.
A tilted plane intersecting a 45-degree cone gives three vertex normals
inside a 54-degree test angle but an edge midpoint outside: require
continuous rejection, and Inconclusive with one-cell budget. This synthetic
large angle is a mathematical counterexample, NOT a profile recommendation.
Projected hull containing axis, reversed axis, invalid/degenerate inputs
fail closed. Nine new isolated cases, exact total 171; require four evidence
records. All historical tests and workflow gates retained.

Separate S02B trim/topology/coverage proof and V02 exact STEP import remain
open. No mesh production, fixture admission, Worker, Viewer, schema or
product changes; no default angle. Physical validation not performed.
CI pending, no local .NET run, product HOLD. Do not merge #181 before #182
independent review and owner-authorized foundation merge.
