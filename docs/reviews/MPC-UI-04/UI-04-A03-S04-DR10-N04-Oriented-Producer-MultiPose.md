# MPC-UI-04-A03-S04 — DR10-N04 oriented producer multi-pose qualification [HARDEN]

Date: 2026-12-22. Start/Reviewed: 86420288c47ff68c0e2ebd894abc33c05a562240.
Branch: feature/MPC-UI-04-A03-reference-manifest (draft PR #182).

## Verify-first evidence

S03 exact-head runs 50898396868 (Mesh Transport), 50898396877 (Renderer),
50898396986 (Full): success. Renderer isolated mesh tests 150/150; six
generalized hemisphere trim records cover world-Z, oblique and large translation.
DR10-N04 remains open until a second independent axis/translation is tested
on actual producer output, not an analytically constructed mesh.

## Acceptance

- Transform reviewed original T003 in memory (14 point and 18 direction
  entities; representation root placement unchanged), radius and height 50 mm.
- Independent right-handed rational frame, origin (17,-23,31) and
  (900000,-900000,900000) mm. Independently import and reconcile reference
  source faces, topology, planes and cylinder supports before production.
- Exercise the actual oriented producer for each pose, with absent angle and
  explicit pi/360 rad (test input only). Whole triangle radial and plane,
  supplied normal, facet winding, explicit angle and independent trim coverage.
  Numerical reserve is not a machining tolerance. Require original triangle
  counts and analytic sagitta, four coverage records per case.
- Exact isolated count increases to 154, four new required evidence files.
  All existing build/test and admission checks retained.

No new fixture acceptance, manifest row, production geometry change, Worker
or Viewer route. DR10-N05 remains separate. Product HOLD, physical validation
not performed. No local computer operation. Closing commit and results are
the PR exact-head delivery and CI; new result pending.
