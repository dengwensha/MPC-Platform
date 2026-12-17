# MPC-B6-03 — MS-01 Owner decisions and evidence reconciliation (OD03-R00)
Date: 2026-12-17. Owner explicitly approved O1–O6 in conversation, with GitHub-only execution and no intervention on local PC. Source: supplied Senior Re-Review of 4aafe78, section 6. Start reviewed SHA 4aafe78375d790222c859dd6a3f85f8a28f2dd2f; product main 3dc27076e226f02edf8e44ffab9de879bd965d2e.

## Owner decisions (approved, scope as written)
| ID | Decision | Constraint |
|---|---|---|
| O1 | Accept MD01 replacement documentation baseline B6-ADR/VM/GC-R01 | Original 52/44/11 historical only; no restored historical traceability claim. F01/F02 owner condition satisfied; record for Senior confirmation. |
| O2 | Keep resident peak as acceptance metric if P1 proves post-exit observability; otherwise evaluate commit peak | Rebaseline same corpus/machine before any metric change; historical 512/410 MiB values cannot be transferred automatically. No new limit approved. |
| O3 | Set explicit GC limit based on P2 measurements | No numeric GC limit selected yet. Record effective GC settings, managed OOM and native commit separately. |
| O4 | Prioritize shared netstandard2.0 supervisor library | P3 must prove net48/net8 interoperability, admission and crash cleanup. External supervisor only if demonstrated need. No new product project authorized. |
| O5 | Authorize separate small OOM correction product PR | Verify four catch-all paths, distinguish managed OOM from native denial; no claim all native failures observable. Independent review and exact-SHA CI before merge. |
| O6 | Authorize isolated P1–P3 prototypes | No product output or enforcement; GitHub-only preparation/execution where suitable, no owner PC intervention. Physical corpus access not assumed. |

## Source reconciliation
- Original SR02 B6 export (sections 40–45, 50–52) archived at commit 126bcdb6df5ae776e863e2974dbebde0e015a27d; Git blob ef463413733741569d20ba446f7e6187ff59d164 matches uploaded original bytes. SHA-256 6dc0663b473e44ea5c5ad9253abb5f204dbb17cfaf45aaf2d3cffcd6bf29b64a. Section 46–49 concerns CNC, excluded by source author. T6 source condition met per Senior §2; F07 source disposition recorded. D02 startup incremental <=1MiB and optimization stop condition retained.
- Senior Re-Review text archived at 741a29a86473f32f76e64bca5a665c37a4f91c0a; extracted representation, not original binary. F08/F09 satisfied and F10 superseded per new reviewer; no product acceptance inferred.
- Full original Senior rev8 (sections 1–7) not located in available files by title search; earlier partial DOCX is NOT a substitute. G1 source attachment condition remains OPEN. Do not claim full MS-01 closure.
- N01–N08 recorded in supplied re-review; next revision of ADR/VM/RM must account for each. N01 post-exit resident observability; N02 GC/job interaction; N03 OOM classification; N04 kill-on-close and ActiveProcesses=0; N05 shared library first; N06 GC/OOM/probe-vs-Worker/fresh-JIT test additions and naming; N07 draft PR and source archive; N08 proportionality, defer neutral fixture unless needed. Keep existing STEP-only scope.

## Gate status
Senior G3 PASS for independent architecture/issuer tests and non-enforcing instrumentation. Owner authorizes prototypes and separate N03 PR as above. G4/G5 HOLD, G6/M2/production NO-GO. PR #147 DO NOT MERGE; T3 separate product prerequisite. No code/test/workflow modifications or local PC work in MS01. Draft documentation PR only, no merge. Next MS02 architecture guard tests VM020 and VM023, on separately scoped branch after start gate. P1/P2/P3 evidence and ADR revisions pending.
