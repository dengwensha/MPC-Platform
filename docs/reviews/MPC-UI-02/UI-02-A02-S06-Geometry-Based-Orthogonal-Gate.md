# MPC-UI-02-A02-S06 — Geometry-based orthogonal admission (headless)
2026-12-20 | New Build | Prototype only

## Verify-first
Start f958ba658c5f1d28f9b0d29903c2d2fea47c10f0; CI merge 1fe3500aa884196e7341ece85c7edc490f027ca5 has zero file differences. Runs 50631079875 and 50631079879: 8/8 jobs success; 2298/2298 full regression, 26/26 isolated mesh; Release 0 warnings. S05 geometric grid independent of triangles, but not yet in the preview service. T103 source face #407 has four bounds; multiple hole support is outside this sprint.

## Change and gate
Explicit CreateOrthogonalForProbe uses the same single captured canonical import, face validation, topology and mesh creation as the general planar probe. Before source binding/publication, exact orthogonal grid must pass and mesh area/signed volume must agree with independent grid values (absolute 1e-7 or relative 1e-10, whichever larger). Known scope/geometry rejections have a separate diagnostic; unknown/invariant/resource/cancellation errors propagate. No snapping, healing, scaling, second parser, external dependency or Viewer change.

Acceptance: exact 29/29 isolated tests and unchanged full regression. T001 12 triangles, area 23200 mm², volume 160000 mm³; T101 28 triangles, area 25200 mm², volume 136000 mm³. Original, CRLF and benign header variant must produce identical T101 mesh content but distinct source fingerprints. A rigidly rotated T001 must succeed on the general planar path and be rejected on the exact orthogonal path, proving the extra gate is exercised. Curved, malformed/inconsistent, empty and cancelled controls must not publish a mesh. Existing Viewer exact T101 allowlist unchanged. S05 crossing/contact controls remain. CI pending for this commit; no local tests or physical claim.

## Scope / next
Axis-aligned bounded planar faces only (one optional inner loop, 32 total vertices/face, 64 faces, 24 coordinate levels per axis, 4096 grid patches); no general B-Rep validity claim. Next: evaluate controlled acceptance in Viewer and multi-inner-loop support (T103). Main and #156 stay unchanged, draft #175 only. No merge authorization. G4/G5/G6 product holds and Worker isolation remain.
