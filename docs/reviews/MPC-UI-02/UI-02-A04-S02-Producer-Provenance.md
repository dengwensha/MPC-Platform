# MPC-UI-02-A04-S02 — Bind actual producer provenance [HARDEN]

Start: fd2bffac4b36546cd7708a4286ee60e396a72038. S01 Renderer 50672053893 and full validation 50672053827 PASS. DR5-N02 partial.

At the successful canonical preview boundary, bind the completed route: mpc.planar.legacy / mpc.planar.contour / mpc.planar.orthogonal (audited contour route), all flat, planar-not-applicable; mpc.cylinder and mpc.sphere, smooth permitted, bounded chordal 0.01 mm. Cylinder caps retain flat normals; smooth is permission for curved triangles, not global normal recomputation. Planar-not-applicable does not assert zero geometric error. Version 1 denotes the current experimental producer profile; the sphere's existing surface budget becomes internal for reuse, not a changed tolerance. Cylinder uses its existing chord budget and exact aligned rings. Source SHA and face links remain separate; no admission, sampling, topology, vertex, index, normal or tolerance changes.

T001 CI transfer evidence schema 3 now records provenance and fixture-specific reader checks it before constructing a tagged snapshot; ordered mesh content fingerprint remains v1 and independent of metadata. Three rehashed metadata negative controls increase evidence checks 6 to 9. New focused fact covers all five Viewer and five headless routes and untagged/hash equivalence; isolated mesh total 48. Existing geometry and rejection tests retained. No Core/Worker, renderer enforcement, package or allowlist changes.

CI required: exact 35 contract / 48 isolated mesh, 9 evidence rejections, full validation and renderer. Local .NET SDK unavailable; CI is runtime evidence. S03 enforces declared normal policy. DR5-N02 remains open until S04 review.
