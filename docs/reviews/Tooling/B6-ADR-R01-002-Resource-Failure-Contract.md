# B6-ADR-R01-002 — Resource Failure Contract (C2)
Date: 2026-12-17 Europe/Istanbul. R00 PROPOSED; owner and independent Senior approval pending. DOCS ONLY.
Start 745fa9b6f0bad6be91ef4a0a78753cc08b64be2c; main 3dc27076e226f02edf8e44ffab9de879bd965d2e.
Sources: ER01/TM01 ER-01/02/04/05/06/08; MD01; Senior F04; #141 §40; B6-ADR-R01-001 (proposed, not approved).

## Verified current code
At main 3dc2707, src/MPC.Host.SolidWorks:
- Worker/WorkerCompletionResult.cs blob bb93fd13029a8d23a334c301dfba5994ca41b11d: IsSuccessful = Completed and exit code 0; incomplete observation has no exit code.
- Worker/WorkerCompletionStatus.cs blob d81b3feaff3992edcb9a44f4d2d28ea1c046ad88: Completed=0, TimedOut=1, ObservationFailed=2.
- Worker/WorkerProcessHandle.cs blob 4f4c1e536ea97ae468ae2bfcbc3fa84998830a26: single observation and disposal; no explicit resource proof.
- Commands/StepImportHostCommand.cs blob 187e6540aea9a64676fc7c8940856d77f7831e67: timeout/observation failures early return; request ID/version/exit/status validated; failure paths can carry workerResult; transport cleanup best effort.
- Commands/RegionSourceValidationHostCommand.cs blob 7f7e90b56dad1dc5dc2d8dec960bbb1fee1ea70b: noncompleted observation rejected; request/outcome validation and exit code agreement; some failures retain workerResult; provenance match only, not manufacturing readiness.
- C1 documents existing completion observer's best-effort termination and 5000ms wait. Do not treat handle disposal as confirmed exit.
No resource-specific acceptance proof in inspected paths. Existing unrelated import/region behavior is not altered by this design.

## Proposed guarded-capture contract
Resource supervision is distinct from process exit and domain acceptance. A candidate payload is quarantined in request-scoped transport; it is never a consumer result until containment, terminal observation, resource evidence, identity/schema and domain gate checks all pass. Existing exit=0 is necessary for a successful guarded operation, not sufficient. Non-success exposes typed diagnostics only, never usable geometry, topology, target decisions or partial payloads. No automatic retry, limit increase or unguarded fallback. Manual new request requires fresh identity and admission, subject to C3.
State sequence: Requested -> Admitted -> ContainmentReady -> Running -> TerminalObserved -> EvidenceValidated -> ResultValidated -> Published. Any blocking condition before Published -> Rejected -> CleanupPending/Confirmed. State names conceptual, not wire enum. Terminal decision is immutable; never promote a rejected request on late success, late file write or late event. Publication must be atomic relative to cancellation/failure finalization; C3/C4 define synchronization and authority.
Success requires affirmative trustworthy resource evidence for complete scope, both C1 constraints if approved, confirmed process/tree exit and no outstanding blocking condition. Missing, contradictory, stale or incomplete evidence rejects. Do not infer absence of violation from exit code, peak <=cap, absence of OOM text or absence of a best-effort Job Object notification. A denied allocation can be caught and followed by exit 0; feasibility of reliably detecting relevant denial/violation remains a BLOCKING prototype question. If reliable classification cannot be established, no guarded product acceptance; return to owner/Senior to revise mechanism/contract. Do not invent OS guarantees.
On confirmed breach, stop admitting work, revoke candidate result, request termination of contained execution, verify exit/descendant absence, then cleanup. On failed/unconfirmed termination, quarantine artifacts and retain supervision/admission block until confirmed safe; never release serial capture permit just because timeout returned. Kill-on-close is a candidate defense, not proof; bounded wait policy and escalation to be defined C3. No indefinite caller blocking requirement inferred. No deleting live worker transport as proof of termination.
Diagnostics: request ID, operation, exact policy version, stage, metric and byte limits, observed values, evidence validity, primary blocking reason, secondary reasons, cleanup/termination state; sanitize paths, raw CAD and sensitive exception data. Logs never grant acceptance.

## Logical typed outcomes (proposed)
ResourceLimitExceeded = verified violation; ResourceGuardInitializationFailed = no trustworthy containment; ResourceObservationFailed = evidence insufficient or contradictory; WorkerTerminationUnconfirmed = cleanup cannot establish safe exit; TimedOut; Cancelled; WorkerExecutionFailed; ResultIntegrityFailed. Preserve multiple independent reasons; first latched blocker primary, subsequent cleanup failures secondary; simultaneous observed events require deterministic arbitration defined/tested with C3, not guessed from wall-clock order. Resource failure always blocks acceptance regardless of process success. Unknown breach classification is observation failure, not falsely asserted limit exceedance. No existing enum numbers, JSON schema or wire contract changed; versioning and compatibility impact to be reviewed before implementation.

## Draft verification candidates (all NOT RUN)
VM-C2-01 verified cap breach + zero exit + valid payload => reject, no payload.
VM-C2-02 denied native/managed allocation handled internally, cap not exceeded => demonstrate reliable blocking evidence or fail feasibility gate.
VM-C2-03 guard setup/assignment fails => no unguarded capture, typed rejection.
VM-C2-04 evidence missing, delayed, corrupted or conflicting => reject; late success cannot reverse decision.
VM-C2-05 timeout/cancel/resource failure races and repeated terminal signals => one immutable disposition, all observed independent reasons retained.
VM-C2-06 termination fails, descendant remains, or wait returns false => no publication, quarantine, no new serial admission until safe.
VM-C2-07 stale/mismatched request, partial/malformed result, nonzero exit or domain rejection => no accepted payload; ordinary diagnostics only.
VM-C2-08 success path with complete affirmative evidence and all gates => exactly one publication; no premature visibility.
VM-C2-09 no auto retry/limit increase/fallback, safe manual new request identity; logging privacy and transport cleanup.
VM-C2-10 legacy import and region source semantics/wire compatibility remain unchanged outside approved guarded scope; regression on future implementation SHA.
IDs provisional; expected results are design, not measured PASS.

## Disposition
F04 proposed resolution, not CLOSED. C1 and C2 pending owner/Senior acceptance; detection of denied allocation and trustworthy final observation are unresolved implementation feasibility blockers. C3 capture lifecycle and C4 gate location remain open. T3 prerequisite remains; #147 DO NOT MERGE; physical NOT RUN; M2/production NO-GO. No source, test, workflow or main changes; no local/build/CI execution. Independent re-review before closure.
