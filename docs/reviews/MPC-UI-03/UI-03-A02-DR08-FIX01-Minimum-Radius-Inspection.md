# MPC-UI-03-A02-DR08-FIX01 — Minimum radius inspection [HARDEN]

Date: 2026-12-21. Start: `9275d426bbb95e742fc81bbe3529040075fe7456`. PR #179 / foundation #156 remain draft.

Verify-first: DR08 exact-head Full Validation 50810307006, Renderer 50810307014 and Transport 50810306991 completed successfully. DR8-N01 is confirmed: the selected radius is bound to the profile, but the result was not transmitted to the parent or stored with the evidence. No new surface family admitted.

Minimum intervention: constant-radius face inspection, separately from producer provenance, derived from canonical face surfaces in the worker, bound to stable source-face IDs, verified in the parent against a separate canonical import. Planar faces have no applicable radius (null, false). The flag is strictly actual radius < selected minimum; no geometry alteration, no default angle, no tool-access or manufacturing conclusion. Independently imported reference uses the existing MPC importer, not a second CAD kernel.

The opt-in mesh payload uses MPM3/version 3 (v2 envelope/profile unchanged); schema-5 evidence includes face inspection and rejects the previous schema. Legacy v1 mesh/provenance and renderer remain untouched. Existing experimental schema-4 bytes are historical evidence, not accepted as schema 5. No format migration is claimed.

Acceptance: T003 selected 60 mm returns two radius-50 faces flagged true and two planar N/A; ordered mesh content must equal selected 2 mm/no-angle case. Parent must reject a rehashed false/true flag mutation and a plausible but incorrect actual radius for both T002 and T003. Evidence replay rejects an altered face flag even with recomputed JSON digest; CI persists and checks five actual Worker evidence sets. All three workflows required; no claim of PASS until exact-head results. DR8-N01 remains pending review.

Closure sequence (scope freeze; no new geometry): DR8-N02 trim/coverage, DR7-N01 diagnostic envelope, DR7-N02 Worker failure/close lifecycle and DR8-N03 Viewer integration, DR8-N04 fixture assumptions, DR8-N05 independent archived replay. Reconcile remaining DR6/DR7 and physical/product gates separately with explicit evidence; no silent closure or product readiness. No main/foundation merge without Owner authorization.
