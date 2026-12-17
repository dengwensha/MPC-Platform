# B6-ADR-R01-003 — Capture Lifecycle Contract (C3)
Date: 2026-12-17 Europe/Istanbul. R00 PROPOSED; owner and independent Senior approval pending. DOCS ONLY.
Start c71cd0025c4af7e27d198bfed348c41002eff1a1; main 3dc27076e226f02edf8e44ffab9de879bd965d2e.
Sources: ER01/TM01 ER-01/06/07/08/11; Senior F05; #141 §40; ADR-R01-001 and 002 (proposed). No historical K IDs inferred.

## Current code verification
At pinned main 3dc2707:
- src/MPC.Application/Inventory/InventoryEvidence.cs blob aa4d7ab6bc387bfa9db6b9473558bc822a081f06: operation-owned ImportSession retains inventory; evidence has no back-reference to session; ownership uses reference equality, not equal document hashes; CaptureFromFile reads private bytes once, hashes them and parses a non-writable stream over same bytes. Target data produced from captured inventory. No global cache/finalizer in this session design.
- src/MPC.Worker/WorkerProcessRunner.cs blob 1f40582d3baedcdd2dba8d62d280fb0383028cef: request read, synchronous processor invocation, result serialization/write and exit mapping. Cancellation token applies to async transport; this does not establish cancellation of synchronous capture. Existing result path is directly written, not guarded publication.
- src/MPC.Host.SolidWorks/Worker/SystemProcessExecution.cs blob 3d437b8b0ff3053b6bfaf4a1f975e7dcd40baaf6: WaitForExit, Process.Kill and Dispose; no confirmed tree termination.
- src/MPC.Contracts/WorkerOperationKind.cs blob beb3c17647756af0906f4c82ccf033aaa6757f88: AnalyzeModel=0, ValidateRegionSource=1. No guarded capture operation defined in this enum. Existing operation semantics and enum values stay unchanged unless separate approved versioned change.
No global admission control or capture cancellation guarantee established by these inspected files.

## Proposed scope and lifecycle
Guarded first-consumer capture covers admission, isolated process startup, request read, same-byte source acquisition/hash/provenance, complete capture and required target/A1 checks, candidate serialization, process exit and final evidence validation, publication/rejection, cleanup and permit release. No unrelated legacy import/region behavior change, no new CAD dependency, no extra geometry/CAM acceptance implied.
One fresh dedicated Worker per admitted capture (no pool/cache/reuse). One admitted guarded capture per workstation/user deployment scope across cooperating clients, not merely per Host object or process. Exact cross-process identity/security scope and admission mechanism must be designed/prototyped; machine-wide protection across unrelated users/services is not established. If scope cannot be guaranteed, block multi-client deployment until resolved. No unbounded queue: propose immediate typed Busy rejection for competing request; no automatic retry. Admission acquired before process launch, owned by supervisor, held through confirmed contained process/tree exit and transport cleanup or verified quarantine. Crash recovery must prove previous execution gone before new admission; lock abandonment alone is insufficient.
Request-scoped unique identity and private transport; immutable captured bytes, same inventory owner, no reuse of previous result or source reread. Preserve existing C1 issuer and direct A1 semantics (domain C1 distinct from B6-C1 memory contract). Candidate artifacts inaccessible through consumer acceptance path; bounded result validation after confirmed terminal observation. No partial payload on rejection.

## State and cancellation
Requested -> Admitted -> ContainmentReady -> Running -> TerminalObserved -> EvidenceValidated -> ResultValidated -> Published or Rejected -> CleanupConfirmed -> Released.
Any blocker latches Rejected before publication; one serialized supervisor decision authority. Cancel/timeout and publication contend at same atomic decision boundary; cancel observed before commit blocks publication, after commit cannot retroactively retract successful result. Record all independently observed failure reasons; proposed arbitration for simultaneously pending events: verified resource violation, evidence/guard failure, cancellation, timeout, execution/integrity failure, then success. First latched blocker remains primary; cleanup status independent. Exact ordering and event completeness to be verified, not assumed.
Cancellation is cooperative where supported, external containment termination otherwise; no claim synchronous parser is currently cancellable. Deadline uses monotonic elapsed time; no reset on progress/retry. Preserve historical 10s capture proposal and 30s Host command context as distinct, not approved new runtime thresholds. Timeout and cleanup grace values require explicit later decision/measurement. Caller can receive rejection while cleanup pending; supervisor must retain admission block and quarantine until safe. Never infer exit from Dispose, lock release or wait timeout. No automatic cap increase, fallback or restart.
If supervisor crashes, recover or quarantine using trustworthy OS process/job identity (not PID alone); inability to confirm prior execution prevents admission. Kill-on-close candidate, not proof. No unsafe stale lock deletion. Resource peak covers Worker launch through exit including serialization; measure admission, preparation, result validation and cleanup times separately. Host memory outside Worker cap must be monitored separately; no total workstation bound inferred.
Cleanup failure: no new capture if live execution or artifact isolation uncertain; confirmed-dead isolated artifacts may be quarantined with explicit cleanup status, bounded retention and later authorized cleanup. Never delete live transport as evidence of termination. Privacy: no raw CAD or sensitive paths in shared diagnostics.

## Draft verification candidates (all NOT RUN)
VM-C3-01 lifecycle happy path, exactly one permit and publication, release after safe cleanup.
VM-C3-02 same-client concurrent requests and distinct cooperating Host/standalone clients: at most one admitted capture, Busy for others.
VM-C3-03 guard setup/launch failure at each boundary: no leaked execution or permit; no unguarded fallback.
VM-C3-04 cancellation before admission, during launch, capture, serialization and pre-publication: reject and safe cleanup.
VM-C3-05 timeout/late result/cancel-publication race: deterministic immutable terminal decision, no premature permit release.
VM-C3-06 failed termination/descendant remains: quarantine and admission block until confirmed safe.
VM-C3-07 supervisor crash/abandoned admission/PID reuse: no unsafe recovery or overlapping capture.
VM-C3-08 same source hash across requests, modified source after capture, stale transport: preserve same-byte identity and session ownership; reject cross-request evidence.
VM-C3-09 no cache/pool or previous payload reuse; measure fresh Worker startup through exit, separate host overhead.
VM-C3-10 cleanup failure, bounded artifact quarantine, privacy and idempotent cleanup.
VM-C3-11 monotonic deadline and phase accounting; no automatic retry or deadline reset.
VM-C3-12 existing AnalyzeModel/ValidateRegionSource regression and contract compatibility on future implementation SHA.
Provisional IDs; tests not implemented or executed. No numeric acceptance beyond proposed C1 limits inferred.

## Disposition
F05 proposed resolution, not CLOSED. Cross-client admission scope/mechanism, crash recovery, exact deadlines, denied-allocation detection (C2) and terminal evidence feasibility remain blockers. C4 defines placement and authority; no new project or operation enum approved. Owner/Senior approval pending. T3 open, #147 DO NOT MERGE, physical NOT RUN, M2 NO-GO. No source/tests/workflow/main changes or local/build/CI execution.
