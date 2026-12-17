# MPC-B6-03R01-ER01 / TM01 — Evidence recovery and traceability baseline
Date: 2026-12-17 Europe/Istanbul. Revision R00. Classification VERIFY / DOCS ONLY. Status PARTIAL, not closure.
Owner authorized GitHub-only work and requested independent re-review after evidence assembly. Local checkout/build/physical tests deferred.
Start main: 3dc27076e226f02edf8e44ffab9de879bd965d2e. No changes to main, #147, historical archives or product code authorized.

## Evidence taxonomy
E1 = commit-pinned repository document; E2 = mutable PR/issue historical record, not verbatim Senior source; E3 = supplied Senior report; E4 = conversation summary, not normative evidence; E0 = unresolved.
Source access is not test execution or new approval.

## Source index
- S01 E1: [A01 closure](https://github.com/dengwensha/MPC-Platform/blob/0637bbd/docs/reviews/Tooling/B6-02R01-A01-Closure.md), blob b96502ad21bf6a6ee45d4eee7bb1d279d6fd65df.
- S02 E1: [A02 reconciliation](https://github.com/dengwensha/MPC-Platform/blob/0637bbd/docs/reviews/Tooling/B6-02R01-A02-Reconciliation.md), blob 9072771c7b2dd4c6c971fb6e10351c4836e5615e.
- S03 E1: [Option A results](https://github.com/dengwensha/MPC-Platform/blob/0637bbd/docs/reviews/Tooling/B6-A-Results.md), blob 16f3e19b09060e1387940ef1a6bfbf19d3e6642f.
- S04 E1: [Option A design](https://github.com/dengwensha/MPC-Platform/blob/0637bbd/docs/reviews/Tooling/B6-Option-A-Design.md), blob 1f9336313218a04ee0932544defaf6c159fbf531.
- S05 E1: [September SR02 reconciliation](https://github.com/dengwensha/MPC-Platform/blob/3dc27076e226f02edf8e44ffab9de879bd965d2e/docs/reviews/P01/SR02-Final-Independent-Verification-Reconciliation.md), blob d79aa00acf6495fe4722aefc605e2d2967fddec2. This names an original DOCX but is not the later §45–49 text.
- S06 E2: [#141](https://github.com/dengwensha/MPC-Platform/issues/141), open, body updated 2026-11-25T10:22:00Z.
- S07 E2: [#147](https://github.com/dengwensha/MPC-Platform/pull/147), open draft DO NOT MERGE, measured SHA 6e560cd02bc726aa721b582a16bf0dd556454b96 as recorded in body.
- S08 E2: [#142](https://github.com/dengwensha/MPC-Platform/pull/142), measurement; [#143](https://github.com/dengwensha/MPC-Platform/pull/143), work/allocation; [#144](https://github.com/dengwensha/MPC-Platform/pull/144), profiling; [#145](https://github.com/dengwensha/MPC-Platform/pull/145), retention/source guard; [#146](https://github.com/dengwensha/MPC-Platform/pull/146), B rejection corrected by §44.
- S09 E2: [#148](https://github.com/dengwensha/MPC-Platform/pull/148), open monthly draft; [#149](https://github.com/dengwensha/MPC-Platform/pull/149), CNC design only; [#150](https://github.com/dengwensha/MPC-Platform/pull/150), CNC crypto API finding only. Do not confuse CNC C1–C4 with B6-03 design gaps.
- S10 E3: Owner-supplied MPC-B6-03 Senior Review Raporu — TR01, ADR01, VM01, SR01, 17 Dec 2026, pp1–3. Original attachment not published in this commit; reviewer must receive it separately.

## Requirements traceability (recovered records, not original 52 ADRs)
| ID | Requirement / disposition | Source | Verification / remaining gate |
|---|---|---|---|
| D01 | Conditional allocation tradeoff, not measured PASS | S01 S02 | Real Worker/private Windows20 and separate product review |
| D02 | Incremental startup <=1 MiB | S01 S02 | Evaluator correction reported PASS; actual Worker separate |
| D03 | One optional optimization outside M2 critical path | S01 S02 | Preserve scope |
| D04 | Design authorized only | S01 S02 | No product acceptance |
| ER-01 | Single concurrent capture | S06 §40 | Design capture ownership/concurrency tests |
| ER-02 | 512 MiB prerequisite; no automatic increase | S06 S03 S04 | Define metric and enforcement |
| ER-03 | Approx 410 MiB R03 objective or reasoned owner bound | S06 §40 | Objective, not a hard limit or measured Worker pass |
| ER-04 | External resource enforcement; Job Object example only | S06 §40 | Design, prototype and verify |
| ER-05 | No success on limit breach | S06 §40 | Typed fail-closed contract pending; S10 recommends no partial result or retry |
| ER-06 | Actual Worker measurement | S06 S08 | NOT RUN |
| ER-07 | Full private Windows20 on owner 16 GB workstation | S06 S07 | NOT RUN; public9 not a substitute |
| ER-08 | Same-inventory A1/C1 and decision/reason semantics preserved | S04 S06 S07 | Exact regression on future product SHA |
| ER-09 | No speculative optimization before evidence | S06 | Measure before product changes |
| ER-10 | #147 experiment never merge; separate product PR | S07 S03 | OPEN draft; preserve |
| ER-11 | Ordinary-file 5 s aspirational target; 10 s capture ceiling proposal distinct from §44 experimental first-call bound | S06 S08 S04 | Product timeout contract unresolved |
| T3 | A0 TargetProducer dictionary mutation product PR prerequisite | S01 S02 | OPEN |
| T6 | Original SR02 §45–49 reconciliation | S02 S10 | OPEN |

ER identifiers are newly assigned traceability labels, not recovered ADR identifiers or owner approvals.
## Historical experimental bounds (not Worker acceptance)
S04 §44: R03 peak reduction >=15% each trial; R03 warm time increase <=20%; baseline >1s files <=25%; first call <=10s; warm allocation <=30%; retained heap ±1 MiB; startup corrected to incremental <=1 MiB by D02. Peak pass plus time/allocation exceedance requires owner tradeoff, not auto approval/rejection. S03 reports R03 peak reductions Linux 24.75/28.53%, public Windows 28.27/28.41%; warm allocation +35.36%. S01 reports corrected startup PASS but allocation FAIL in both scopes and Windows scope incomplete. These are historical probe/evaluator records, not newly rerun tests. No raw archive hashes recomputed here.

## Search ledger
Default branch code search B6-03/B6-02R01 and commit search B6-03 returned no hits. SR02 returned reconciliation documents. Eight branch compares versus main: row-retention 0 ahead/9 behind; evaluator 6/5; A measurements 3/5; two-pass 2/5; capture 0/17; component release 0/6; live heap 0/11; target allocation 0/14. Five ancestor branches have no unique current commits; this does not rule out deleted historical files. Read S01–S09; issue searches B6-03, 52+44, 512 MiB, SR02+45 returned no hits despite direct #141 retrieval; search not exhaustive. #141/#147/#150 comments empty; #147 reviews and inline threads empty. No full original 52/44/11 lists found. Original §45–49 not recovered; partial CNC references not a substitute. Prior conversation/library search yielded summaries or supplied Senior report, not the full originals.

## Findings and gates
F01/F02/F07 partial investigation, OPEN for closure; F03 metric OPEN; F04 limit contract OPEN; F05 capture scope OPEN (serial requirement recovered); F06 gate placement OPEN. Original 52/44/11 traceability remains 0/52, 0/44, 0/11 per S10, not project completion percentages. Do not carry these counts into a new normative baseline unless originals recovered. If recovery ends without originals, K01–K09 must be sourced and re-presented under new numbered ADRs, with owner approval and derived verification/gate criteria. Do not invent missing K texts or map ER IDs to them.
Next: reconcile missing-source disposition, define new ADRs/verification matrix only from actual evidence and explicit decisions, assemble reviewer packet; independent re-review before closure. Architecture guard tests and measurement instrumentation only as separately authorized bounded work; no limit-enforcing product code before four B6 design gaps closed.
Physical HOLD/NOT RUN; B6-03 Completion HOLD; M2/production NO-GO; #147 DO NOT MERGE. No CI/build claimed for this record.
