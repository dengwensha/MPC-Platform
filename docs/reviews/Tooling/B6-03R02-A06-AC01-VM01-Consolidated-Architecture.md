# B6-03R02-A06 — Consolidated architecture and verification matrix (AC01/VM01-R01)
Date 2026-12-17 Europe/Istanbul. DOCS ONLY. Start 66ba2e03d0de66e52e57886edac8353031f83b5c; main 3dc27076e226f02edf8e44ffab9de879bd965d2e.
All six inputs reread at Start. Owner supports architectural direction conditionally (OD01), STEP-only current scope locked (OD02). No blanket implementation approval.
## Decision register
| Decision | Pinned source commit | State |
|---|---|---|
| B6-ADR-R01-001 C1 | 745fa9b6f0bad6be91ef4a0a78753cc08b64be2c | PROPOSED: resident acceptance plus new commit cap, feasibility pending |
| B6-ADR-R01-002 C2 | c71cd0025c4af7e27d198bfed348c41002eff1a1 | PROPOSED: fail-closed typed outcomes |
| B6-ADR-R01-003 C3 | 3f989cf6ad70ce9e63a8fcb98502bb946b3a5ce3 | PROPOSED: fresh isolated Worker, serial admission |
| B6-ADR-R01-004 C4 | 0e89cd3e2f2771b9ad00966fd5671f19592ee87d | PROPOSED: external runtime publication authority |
| OD01/FMT-01 | b53b4c50a6ca4b0057d3b4dda4c56f9d98aa70cd | Owner direction supported; detailed boundary proposal pending |
| OD02 | 66ba2e03d0de66e52e57886edac8353031f83b5c | LOCKED STEP ONLY current scope |
Historical D01–D04 retained, not new measured acceptance. New IDs not recovered historical K01–K09.
## Cross-contract reconciliation (proposed clarifications)
- C1/C2: 512 MiB resident inclusive is acceptance, separate proposed 512 MiB commit cap is containment candidate; 410 MiB R03 objective not a hard limit. Denied allocation with no peak exceedance/zero exit is unresolved; absence of notification not proof. If no reliable evidence, feasibility FAIL, not automatic success.
- C1/C3: measure dedicated Worker lifetime from launch to confirmed exit, including result serialization and Worker-side cleanup, not post-exit supervisor cleanup. Host/supervisor memory and timings separately reported. No new 10s/30s deadline accepted.
- C2/C3/C4: single terminal authority; publication atomic versus cancellation; cleanup/admission state distinct from outcome; release only after confirmed tree exit and safe cleanup or verified isolation of dead-process artifacts. Supervisor crash recovery and event arbitration require proof. No late promotion.
- C4/FMT: domain proof issuance inside Application, runtime publication outside Worker; neutral DTO is not authority. STEP-specific existing Application orchestration remains, neutral core/runtime boundary must be identified before any refactor; no new format or speculative abstraction. No claim all public APIs or hostile same-user/admin access prevented.
- Domain C1 and CNC C1–C4 distinct from B6-C1–C4. T3 dictionary mutation remains separate product prerequisite. No combined manufacturing eligibility inferred.
No contradiction resolved by silently selecting implementation; clarifications remain subject to Senior and specific owner decisions.
## Verification register
45 provisional source scenario IDs mapped exactly once to 29 consolidated test families, 28 in current planning scope and 1 deferred. Families group related assertions, not a claim of fewer individual test cases. Every linked assertion retained; expand into individual cases before execution. Source IDs in ADRs are authoritative draft descriptions. All results NOT RUN or DEFERRED; actual SHA, environment details, raw evidence link and result must be filled at execution, currently NONE. No recovered historical 44 scenario claim.
| Stable ID | Family | Original draft IDs | Planned method/environment | Required expected result | State |
|---|---|---|---|---|---|
| B6-VM-R01-001 | MEM-01 | VM-C1-01 | Boundary unit tests | Both independent byte limits below/equal/above; no rounding or substitution. | NOT RUN |
| B6-VM-R01-002 | MEM-02 | VM-C1-02, VM-C3-09 | Actual Worker instrumentation | Fresh launch through confirmed exit; final high-water evidence, no reuse; separate host overhead; missing metric rejects. | NOT RUN |
| B6-VM-R01-003 | MEM-03 | VM-C1-03, VM-C2-02 | Windows feasibility, native/managed pressure | Exercise denied allocation caught by Worker even at peak <= cap; reliable blocking evidence or feasibility FAIL. | NOT RUN |
| B6-VM-R01-004 | MEM-04 | VM-C1-04, VM-C2-03, VM-C3-03 | Windows launch fault injection | Guard before work; parent job constraints, escape, setup/start failures; no unguarded execution or leaked permit. | NOT RUN |
| B6-VM-R01-005 | MEM-05 | VM-C1-05 | Owner 16GB Windows private20 | Actual Worker per-trial resident and commit bytes; R03 410MiB objective separately; both approved caps; no probe substitution. | NOT RUN |
| B6-VM-R01-006 | MEM-06 | VM-C1-06 | Windows metric divergence test | Shared resident vs commit, transient peaks, serialization and cleanup; independent evidence. | NOT RUN |
| B6-VM-R01-007 | FAIL-01 | VM-C2-01 | Runtime fault injection | Confirmed cap breach + exit zero + valid payload => reject without payload. | NOT RUN |
| B6-VM-R01-008 | FAIL-02 | VM-C2-04 | Evidence fault injection | Missing/delayed/corrupt/conflicting proof rejects; late success cannot reverse. | NOT RUN |
| B6-VM-R01-009 | LIFE-01 | VM-C2-05, VM-C3-05, VM-C4-09 | State machine and race tests | Timeout/cancel/resource/late/duplicate events, deterministic primary and secondary reasons, one immutable terminal decision, no premature permit release. | NOT RUN |
| B6-VM-R01-010 | LIFE-02 | VM-C2-06, VM-C3-06 | Termination fault injection | False wait, remaining descendant, failed termination => quarantine, no publish or new admission until safe. | NOT RUN |
| B6-VM-R01-011 | PUB-01 | VM-C2-07, VM-C4-07 | Identity/schema negative tests | Stale/mismatched request, operation, policy/build/candidate, replay, malformed/partial/oversized output, nonzero exit or domain reject => no accepted payload. | NOT RUN |
| B6-VM-R01-012 | PUB-02 | VM-C2-08, VM-C3-01, VM-C4-12 | End-to-end guarded success | Complete proof, one publication for declared operation, one permit through safe cleanup, no premature visibility or blanket approval. | NOT RUN |
| B6-VM-R01-013 | LIFE-03 | VM-C2-09, VM-C3-10 | Policy and cleanup fault tests | No automatic retry/cap increase/fallback; manual new identity; safe bounded quarantine, privacy, idempotence. | NOT RUN |
| B6-VM-R01-014 | REG-01 | VM-C2-10, VM-C3-12, VM-C4-10 | Exact SHA regression | Legacy import and region wire/enum semantics preserved; provenance/TargetBoundOnly not machining readiness. | NOT RUN |
| B6-VM-R01-015 | LIFE-04 | VM-C3-02 | Cross-client integration | Same/different cooperating clients; <=1 active admission, Busy others, explicitly bounded deployment scope. | NOT RUN |
| B6-VM-R01-016 | LIFE-05 | VM-C3-04 | Cancellation phase tests | Cancel before admission, launch, capture, serialization and pre-publication; reject/cleanup; after commit no retroactive reversal. | NOT RUN |
| B6-VM-R01-017 | LIFE-06 | VM-C3-07 | Crash recovery integration | Supervisor crash/abandoned permit/PID reuse; trustworthy identity, no overlapping execution. | NOT RUN |
| B6-VM-R01-018 | DOM-01 | VM-C3-08, VM-C4-05, VM-FMT-02 | STEP provenance and parity | Same hash different session, mutation after capture, stale transport; same bytes/owner, C1/A1, revision/target/evaluator and diagnostic ordering preserved; exact STEP parity. | NOT RUN |
| B6-VM-R01-019 | LIFE-07 | VM-C3-11 | Monotonic time tests | Phase accounting, no deadline reset or auto retry; numeric deadlines pending. | NOT RUN |
| B6-VM-R01-020 | ARCH-01 | VM-C4-01, VM-FMT-01 | Static/effective dependency audit | No CAD/OS/STEP adapter coupling in designated neutral boundaries; no cycles; exact boundary map needed. | NOT RUN |
| B6-VM-R01-021 | ARCH-02 | VM-C4-02 | Compatibility/IPC prototype | net48 Host and net8 standalone share one runtime authority without direct incompatible assembly ref. | NOT RUN |
| B6-VM-R01-022 | ARCH-03 | VM-C4-03 | Consumer path negative audit | Direct Worker, legacy routing, forged flags, probes/diagnostics cannot authorize guarded consumer. | NOT RUN |
| B6-VM-R01-023 | ARCH-04 | VM-C4-04 | Issuer reflection/source audit | All wrappers and neutral policy; restricted constructors/return paths, no new friend or public minting. | NOT RUN |
| B6-VM-R01-024 | PUB-03 | VM-C4-06 | Independent proof truth table | Resource pass/domain fail and inverse both reject, missing proof rejects. | NOT RUN |
| B6-VM-R01-025 | ARCH-05 | VM-C4-08 | IPC trust/transport feasibility | Peer/process identity, ACL, transport isolation, unsupported peer/routing, bounded explicit threat scope. | NOT RUN |
| B6-VM-R01-026 | ARCH-06 | VM-C4-11 | Platform adapter tests | Unsupported containment fails closed, no fallback; Windows actual verification distinct. | NOT RUN |
| B6-VM-R01-027 | FMT-01 | VM-FMT-03 | Minimal test-only neutral fixture if necessary | Boundary/capability rejection without second parser or production proof issuer; not real format support. | NOT RUN |
| B6-VM-R01-028 | FMT-02 | VM-FMT-04 | STEP admission negatives | Unsupported/mismatched format or insufficient capability rejects; no silent conversion. | NOT RUN |
| B6-VM-R01-029 | FMT-03 | VM-FMT-05 | Deferred separate product scope | Real second-format conformance only after future owner approval; nonblocking B6. | DEFERRED |
## Validation of mapping
Generated set check: expected C1 6 + C2 10 + C3 12 + C4 12 + FMT 5 =45; actual 45 unique; missing 0; duplicate 0. This checks identifier coverage only, not semantic test sufficiency or execution.
## Remaining blockers
Missing original 52/44/11, K01–K09 and SR02 §45–49; Senior source attachment not published. Specific numerical cap, containment/denial evidence, final high-water measurement, cross-client scope, crash recovery, time/cleanup policy, trust/IPC and exact neutral dependency/issuer/consumer boundary unresolved. Owner decisions and independent review required. No source/tests/workflow/main changes; no CI/build/physical execution. #147 DO NOT MERGE; M2/production NO-GO. Next A07 Gate Criteria and Risk Register, then review package.
