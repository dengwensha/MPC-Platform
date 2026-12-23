# MPC-UI-PV03-A01 — Physical validation preparation [NEW BUILD]

Date: 2026-12-23 (Europe/Istanbul). Start/reviewed: 2f0c2eadc0db8dcc59bf32ea01e11f69263b2c22, draft PR #181, no merge.

S07 verified: Renderer 51349750298, Transport 51349750303, Full Validation 51349750288 all success; full regression 2298/2298. Four cone Viewer frames 36/76/24/96 triangles with exact S06 content bindings, all four parent-mutated geometric rejections. Neither CI nor PV02 is hardware evidence for this candidate.

BUILD JUSTIFIED: existing PV02 package contains normal Viewer only, not the opt-in actual Worker connection. Separate internal PV03 artifact contains the exact normal Worker and independent Viewer integration build, five fixtures (four cones, one oblique cylinder), owner script and SHA256 file manifest. Manual entry opens audited real mesh and holds window until owner closes. CI exercises that entry with automatic close, not a physical result. Existing CI gates retained. No default angle, no geometry algorithm changes.

Acceptance of package: all five manual entry frames and close verified in CI, exact content hashes, package script parsed, artifact candidate/checkout identity and digest reconciled. Physical acceptance: per-case automatic lifecycle and manual frame/close on Hardware, OS/runtime/GPU driver evidence, owner screenshots plus shape/orbit/pan/zoom verdict for all five; failure retained as evidence. Hardware-specific product thresholds, pixel accuracy, multi-device support and persistent evidence replay remain open; not closed by this package. Product HOLD, no torus before PV03 and review. No local installation, normal Viewer behavior, main/foundation merge or machine changes.

Owner: download exact trusted CI artifact and reconcile digest, extract in fresh folder, verify manifest using included script. Collect logs and screenshots, return evidence directory as ZIP; no executable redistribution. Compare with previously recorded PV02 single-machine context, but do not re-use its PASS as PV03 evidence.
