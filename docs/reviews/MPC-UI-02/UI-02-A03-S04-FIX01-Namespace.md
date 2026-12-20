# MPC-UI-02-A03-S04-FIX01 — Namespace correction
2026-12-20 | HARDEN | Prototype only

Start/reviewed 8b581f13d60647de3c22531de37cc383dde0445f. Merge checkout 91c3c1bae5319a21481e002b48df5b9d2b5d125d has zero content differences. Full validation 50648645376 success. Renderer 50648645346 failure: planar-face, step-mesh, both source-fingerprint audits and viewer-foundation fail to build with CS0103 at CanonicalSphereSeamSampler.cs lines 22/23; mesh-contract passes, renderer-probe skipped. No sphere test execution claimed.

Root cause: FaceOrientation belongs to MPC.Topology (confirmed enum source and existing cylinder imports), not MPC.Topology.Primitives. Add only the missing using; geometry, thresholds, tests (43 isolated expected), workflow and existing Viewer admission unchanged. Re-run both CI workflows. #175 draft, #156/main untouched; no merge. No local/physical test or closure claim until CI passes.
