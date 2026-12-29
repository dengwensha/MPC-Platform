# MPC-UI-04-A03-S05 — Parent-side conical audit and section-radius evidence [NEW BUILD]

Date: 2026-12-23. Start/Reviewed: f42af793778750715856d3b216c65da52d753f9b.
Branch #181 draft, foundation 647a7b7f2d796f29bdb37e657a2b2818707a760c.
S04-FIX01 exact-head Full 51338649005, Mesh Transport 51338649156,
Renderer 51338649217 all success. Step mesh job 158603956765: 199/199,
three reference and six producer certificates, 30 trim records. The
two 5-degree chord-only meshes both rejected the explicit 4-degree
normal budget. These are bounded prototype test results, not manufacturing
acceptance or general STEP.

## Verify-first and contract boundary

ParametricFaceInspection exposes only ActualRadiusMillimetres (nullable)
and BelowSelectedMachinableRadius (bool). Inspect only supports cylinder,
sphere and plane; cone is explicitly rejected. ParametricMeshProvenance
schema 2 accepts only the cylinder/sphere producer IDs; request, staging
and diagnostics operate on 2/3. Silently substituting a constant cone
radius, flattening the flag, reusing one operation, or adding a producer
to legacy schema would be incorrect. Existing transport must remain
unchanged until explicit separate conical payload/operation/provenance
contract is qualified. BUILD JUSTIFIED for independent parent-side
audit and test-only range evidence; no wire/product admission decision.

## Parent-side proof

Separate strict embedded cones.v1.json is reference data, NOT Worker
allowlist. Four exact source identities with byte counts, apex, frame,
positive trimmed heights, semi-angle and source-face roles. Unknown,
duplicate or malformed schema fields/identities fail closed. Parent
captures bytes and independently imports its own copy; check exact SHA,
root, cone, four oriented planes, all six vertices, nine supporting
edges, directed trim loops and opposed incidence. Reconcile mesh content
fingerprint and complete source-role map. Apply previously qualified
whole-triangle, continuous normal and trim certificates; check planes,
winding, supplied normals and optional explicit angle. All five analytic
face areas reconciled; deterministic binding includes source, root,
profile, ordered content, map and section range. Not authentication.

Circular-section radius range r0=h0*tan(alpha), r1=h1*tan(alpha).
Strict below comparison to caller-selected minimum T:
none below when T<=r0; part below if r0<T<=r1; all below if T>r1.
This is only a geometric radius-range relation; no tool reach,
circumferential curvature, process feasibility or manufacturing
classification. No default angle; no tolerance increase. Preserve
constant-radius inspection semantics and existing protocol unchanged.
No single "actual radius" is fabricated.

Four actual STEP audit cases with selected T=0.1 mm and re-evaluation at
T=3 mm (same content, different binding); one strict boundary test,
one negative matrix (wrong source, identity, mapping and correctly
rehashed displaced geometry), one strict manifest test. Seven new
cases -> 206 isolated; four exact parent audit evidence records.
No production Worker, Viewer or legacy payload/provenance changes;
no new STEP bytes. CI pending; no local .NET/physical validation.
#182 frozen; #156 draft; main unchanged. Product HOLD.
Follow-up: qualify dedicated conical wire operation/payload, range
reporting and diagnostic compatibility, then actual Worker and Viewer.
PV03 mandatory before torus.
