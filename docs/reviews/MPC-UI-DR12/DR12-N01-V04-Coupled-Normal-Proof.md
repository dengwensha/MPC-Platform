# DR12-N01-V04 — Coupled normal certificate [HARDEN]

Date: 2026-12-27 (Europe/Istanbul). Start: ffd805e983f7ec1f2f8279e72ee57e89c89db56b; Foundation 510d0add6ec2f270a03bc7f33e6d4f4415ed35b0; #184 draft, product HOLD. V03 exact-head Renderer 52133019366, Mesh Transport 52133019393, Full 52133019413 PASS; tested merge a05a002dbee8c975e1239bec42a9a204b066d177 has zero changed files against head. 372 isolated cases. Scale 8/8 root certified; adverse analytical 0.283 mm remains rejected; tight source 0.004 mm accepted. Normal remains the expensive stage (same input, explicit angle).

| Fixture | V03 deviation cells | V03 normal cells | V03 median deviation ms | V03 median normal ms |
|---|---:|---:|---:|---:|
| 45 Z | 16 | 16 | 0.5470 | 0.9624 |
| 45 oblique | 36 | 52668 | 0.0903 | 75.3042 |
| 5 Z | 10 | 10 | 0.0570 | 0.1107 |
| 5 oblique | 46 | 721786 | 0.1314 | 1217.0159 |

## Proof before implementation

Use the existing unit facet direction f, exact unit axis n, radial projection w, positive semi-angle alpha, face orientation s in {-1,+1}, and radial nonambiguity floor. The true facet/reference dot at a positive-nappe point is

    D(w) = s (cos(alpha) (f·w)/||w|| - A),
    A = sin(alpha) (f·n).

For explicit angle, let t be the *upper outward endpoint* of the existing interval enclosure of cos(angle). Require t>0. Proving D>=t therefore also proves D>=the exact cosine limit and positive winding. Multiply by the strictly positive radius:

    G(w) = s cos(alpha) (f·w) - K ||w||,
    K = t + s A.

If K>=0, G is concave (linear minus nonnegative coefficient times a convex norm). Since w varies affinely over the cell, G(w)>=sum(lambda_i G(w_i))>=min_i G(w_i). Use the existing interval arithmetic for K and each vertex expression; only if K.Lo>=0 and every vertex G.Lo>=0 may the entire cell be certified. The proven lower dot is t itself, not a sampled minimum. The existing radial convex-hull bound must strictly exceed NormalRadialFloor before using this certificate; vertex directions alone cannot exclude interior axis ambiguity. A negative or indeterminate K, nonpositive t, arithmetic uncertainty, or insufficient vertex lower bounds cannot prove this condition; fall back to the existing interval bound/subdivision and unchanged strict point witnesses. No new default angle, no threshold relaxation, no tolerance or resource-cap change. Null angle remains on the existing path, with its positive winding and radial guard. Supplied unit-normal length/vector checks remain unchanged.

## Exit gates

- Same four source, profile, content and binding identities; same decisions; all deviation/null-angle counts unchanged. Both explicit-angle fixtures should certify in one cell per lateral triangle, with medians logged (not a cross-machine speed warranty).
- Existing independent interior negative with K<0 remains rejected, and axis-enclosing radial hull remains unresolved; wrong winding, supplied normals and angle inputs preserved.
- Independent 5/45-degree patch in both poses, near tight analytic normal limit, root certificate with strict mathematical margin; reversed orientation still supported. No assertion of exact floating equality at boundary.
- Preserve 372 isolated / 65 contract / 2298 core gates, existing negative deviation and tighter profile gates. Exact-head CI required. Remaining P2 broad sweep and exact DR12 modified complete mesh still open. Physical GPU and product performance HOLD.
