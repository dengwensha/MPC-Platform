# MPC-UI-04-A03-S06 — Explicit conical Worker transport [NEW BUILD]

Date: 2026-12-23 (Europe/Istanbul)
Start / reviewed: c3ca4dcf53a719e32ded4bd8f23a9f9f039ea38c
Branch: feature/MPC-UI-04-A03-conical-geometry-verification (draft PR #181)

## Verify and new-build gate
S05 exact-head CI: Renderer 51344667419, Mesh Transport 51344667272 and Full Validation 51344667287 all success; isolated 206/206. Existing operation 2/3 explicitly rejects the cone fixture. MPM3 scalar face inspection and its cylinder/sphere provenance cannot express a conical section range without changing meaning. BUILD JUSTIFIED: separate bounded operation 4, same request/result binding and lifecycle, distinct payload; no change to Viewer or shared mesh provenance.

## Acceptance
- Exact embedded registry, no path/sidecar admission; import captured STEP, route to previously independently qualified producer. Four accepted fixtures, previous operation 2/3 refusal retained.
- MPC4 schema 1: mesh format and content fingerprint version, request SHA256, revision, mesh content SHA256, bounded point/triangle counts, mm/right-handed Z-up by schema, positions/normals/indices/face roles. Checked byte length before allocation. Five ordinals are the registry role order; producer face IDs remapped using its own import, parent separately resolves source IDs and reimports original bytes. No worker-asserted range, implicit angle or constant-radius field.
- Actual normal Worker under existing lifecycle/memory policy: four successes, unreviewed byte identity, one-byte payload cap and incompatible dispatch refusal; bound diagnostics, no failed publication, readmission and staging cleanup.
- All four successes must pass independent parent deviation, normals, trim and section range. Re-encoded wrong geometry with fresh envelope/content hashes, truncation and trailing bytes must be refused. Mutation is parent-side, not an injected Worker defect.
- CI: retain existing controls plus exact four audit sources and three refusals. No new xUnit cases in this slice; 206 remains required. Local compilation unavailable; exact-head CI required.

## Scope and HOLD
Reader and Worker transport experiments only. No Viewer admission, conical rendering, persistent conical evidence bundle/replay, general STEP support, manufacturing verdict, new angle ceiling, main/foundation merge, or new surface family. DR09/DR10 open findings preserved. PV03 physical validation before torus. Product HOLD.
