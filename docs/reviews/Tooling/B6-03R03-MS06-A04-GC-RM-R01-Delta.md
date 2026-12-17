# MS06-A04 — Gate and risk reconciliation
2026-12-17. Preserve GC/RM-R00 and stable IDs. Qualitative risks not closed by scoped CI.
| Risk | Evidence / residual disposition |
|---|---|
| RM001 | O1 replacement accepted, original B6 SR02 MD archived, extracted re-review archived; missing full first rev8 remains high; G1 PARTIAL |
| RM002 | P1/P2 synthetic resident/commit distinct; actual Worker forced-exit evidence open |
| RM003 critical | managed path correction PR154 CI; native denial and zero-exit breach proof open |
| RM004 critical | P2 pre-CLR assignment/P3 breakaway; pre-assignment crash/nested job/failure cleanup open |
| RM005 | P3 same-session Busy/recovery; deployment scope and races open |
| RM006 critical | atomic publication/cancel/timeout not implemented or tested |
| RM007 | P3 post-assignment termination observed; actual cleanup/quarantine and failure handling open |
| RM008 critical | PR153 bounded issuer guards; actual guarded publication bypass paths open |
| RM009 | shared library preferred, actual trust/transport ACL/identity/replay open |
| RM010 | STEP only locked; no second format, neutral fixture conditional defer |
| RM011 critical | independent CI and T3 projected parity; integrated/physical regression pending |
| RM012 | T3 probe only; physical >=16GB private20 and actual Worker budget remain open |
| RM013 | T3 separate #155 experimental CI; no product PR or merge, allocation 37.42% and scope incomplete; independent review needed |
| RM014 critical | no manufacturing readiness; TargetBoundOnly/SourceLinkMatched remain distinct |
| RM015 | P2 GC defaults and explicit synthetic evidence; numeric policy and valid actual R03 fit unresolved |
| RM016 | UX-ERR-01 sanitization bounded; transport privacy and quarantine open |
## Gates
G1 PARTIAL, original full first rev8 absent. G2 CONDITIONAL/PENDING independent review. G3 SCOPED PASS for authorized MS02 and P1–P3 slices; MS05A separately owner authorized, CI pass; T3 prototype CI pass, scope incomplete. G4 HOLD: accepted ADRs, actual Worker instrumentation, denial detection, pre-assignment crash, trust and guarded authority, numerical/deadline policy, T3 separately reviewed product PR all remain. G5 HOLD/NOT RUN: private20, integrated exact SHA, complete VM and physical evidence. G6/M2/production NO-GO. No product acceptance by CI or docs. #147/#155 DO NOT MERGE; #152–154 draft pending independent review. T6 source condition met per prior Senior, F01/F02 owner condition met only, F08/F09 satisfied and F10 superseded per re-review. N07 archive gap open. N08 neutral fixture conditional defer, no scope expansion.
