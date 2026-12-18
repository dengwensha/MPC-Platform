# MPC-UI-02-A06-S02 — Canonical planar solid tessellation probe

Date: 2026-12-18 Europe/Istanbul. [NEW BUILD], isolated synthetic experiment.
Start / reviewed: bb97b4be58ed3a239645c9165d917b5454323405.
Prior exact-head run 50275349220: three jobs passed; planar 28/28, zero
warnings/errors, dependency isolation PASS, 1000-repeat observation 5.736 ms.
BUILD JUSTIFIED: the existing face producer emits one isolated triangle/quad
snapshot; it cannot combine a canonical Solid shell or publish per-face identity
mapping. Reuse that producer unchanged; no renderer, STEP or product change.

- Scope: one bounded, synthetic, connected convex outer shell of 4–64
  supported planar faces, no inner shells/holes or arbitrary CAD geometry.
  Actual shared canonical Vertex/Edge references, not coordinate welding.
  Check Shell.IsClosed, unique faces, edge reference incidence by distinct
  faces with opposite effective edge-use traversal, face adjacency connection,
  distinct vertex positions and face-oriented supporting halfspaces including
  strictly interior vertex centroid. These conservative checks are not a proof
  of arbitrary B-Rep manifoldness or validation of arbitrary malformed models.
- Existing per-face tolerances apply; no new production scale claim. Preserve
  original face normals at sharp seams by using per-face positions; assign
  global triangle indices and snapshot-local ordinal associations; immutable
  ordinal-to-canonical-face-Guid table scoped to the supplied revision.
  No STEP provenance or cross-import identity promise. Any failure returns
  no result. The previous 28 face cases run unchanged ahead of solid cases.
- 14 solid cases: box with 6 faces, 24 render positions and 12 triangles,
  area 52 and signed volume 24 in synthetic units; tetrahedron 4 faces,
  12 render positions, 4 triangles, area 13 + sqrt(244)/2 and volume 4;
  translated box, reversed loop use and read-only face mapping; reject open,
  duplicate face, inner, disconnected and inward shell, bad face winding,
  nonconvex dent, invalid face count and revision. Independent area/volume
  calculations from emitted triangles; not dimensional STEP measurements.
- No product/Core or SDK/package/workflow changes. Existing planar-face job
  executes both case sets, existing neutral-mesh and renderer jobs unchanged.
  No CI PASS until exact-head jobs and output are verified. Product adoption HOLD.
- Subsequent gate: actual STEP T001_PRISM import-to-canonical geometry extraction
  discovery using the existing unit precheck/map/assembly pipeline and source
  face identities. No duplication of parsing or mutation of production result.
