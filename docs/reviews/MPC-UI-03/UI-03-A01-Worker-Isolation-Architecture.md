# MPC-UI-03-A01 — Worker Isolation Architecture [VERIFY]

Date: 2026-12-21 (Europe/Istanbul). Start / Reviewed: d7f2c101a4257492719ef5730bfa15a27b33b224 (CL04, #177 merge). Branch: feature/MPC-UI-03-A01-worker-isolation; base #156 foundation. Closing delivery = commit containing this document. No source, dependency, cap, fixture or workflow mutation.

## Objective and verified baseline

DR06 permits design/mock work, not actual untrusted external tessellation. DR2-N05 is OPEN. Foundation #156 remains draft; main f7f6432c55fbac1ca933c470bcf2915c37d65c47. CL04 merge has zero content delta to reviewed 09a9c89; post-merge foundation PR runs 50677010764 (full validation) and 50677010784 (Desktop Foundation) both success. Full validation checkout 1ca8b4988d1ac2325104edbff515f97f0f2250ad, zero file delta against foundation; full 2298/2298 and compiler 0 warnings/errors. DR06 renderer candidate CI 50675660215 passed on same code; physical evidence not renewed. No local execution.

## Current isolation inventory (source at foundation)

| Boundary | Observed | Disposition |
|---|---|---|
| Viewer `ViewerWindow.ReadStep` / `Task.Run` | Opens file and invokes StepMeshPreviewService in the Viewer process; cancellation is cooperative | NOT isolated; blocked/native calls cannot be terminated by cancellation alone |
| `StepMeshPreviewService.Capture` / GuardedCanonicalGeometryService | 1,048,576-byte bounded capture + sentinel, guarded canonical route and existing fixture allowlist | Preserve unchanged; byte cap is not a process memory limit |
| `MPC.Worker` / WorkerProcessRunner / WorkerRequestProcessor | x64 net8.0, request/result JSON, AnalyzeModel and ValidateRegionSource operations; managed OOM/stack exit classification | Reuse protocol/lifecycle principles, not the existing operation/DTO as mesh transport |
| `MPC.Host.SolidWorks.Worker` | SystemProcessStarter calls Process.Start; CompletionObserver waits then best-effort terminate/wait 5s; no verified pre-execution job containment or terminal tree proof | Do not depend on Host assembly or call legacy launcher a safe supervisor |
| Preview, Mesh.Contract and PlanarFace.Probe | net10.0; current Viewer net10.0-windows | net8 Worker cannot directly reference net10 preview; no silent runtime upgrade or mesh retarget |
| B6 evidence | #152 docs branch eee9103d798dfd12030ba0eb2ba6ea99e52318a4: P3-R-A01–A05 final experiment 324b1981edac7a2cfd007787499b4ea39980ac46, run 50058824900, 22/22 synthetic net48/net8 scenarios; tested common library, atomic launch, retained terminal handle, admission, recovery and cross-thread release | Feasibility evidence, not product integration or net10 Viewer qualification |
| B6 P2-R-A01 | experiment 4627f25215e7edab866b33102d0c52904eb05792, run 50045506189, eight observations of current Worker R03 rejection | Baseline only; not successful mesh/native workload or release memory budget |

B6 source/experiments must not be merged wholesale. #152 is docs-only DO NOT MERGE; #155 is separate DO NOT MERGE. #154 managed failure classification is merged, but native denial, real corpus and G4 remain open. B6 C1–C4 policy and SR03 closure conditions stay independent. Sources: B6-03R03-P3R-A05-Final-Regression-Result.md, P3R-A01-Atomic-Launch-Result.md, P2R-A01-Worker-Baseline-Result.md, SR03-Independent-Review.md and B6-ADR-R01-001-Memory-Budget-Contract.md at the #152 head above.

## Proposed minimal implementation boundary (not yet approved as product architecture)

Keep existing Host/Worker contracts and .NET 8 runtime untouched in this UI scope. Prefer an isolated net10 mesh Worker **prototype** (one request per process) reusing the existing canonical preview rather than porting geometry or upgrading product runtime implicitly. Reuse B6's common OS supervisor design/source only after exact source pin, dependency and net10 qualification; no second independently implemented supervisor. If no shared supervisor can be extracted without changing B6 product gates, stop and coordinate with B6; no unguarded fallback.

Alternatives: A) add mesh operation directly to legacy net8 Worker (incompatible target; requires separately approved M9 migration); B) new independent process supervision stack (duplicates B6 and creates divergent rules); C) dedicated net10 prototype entry point + shared supervisor (recommended, minimizes legacy impact; separate executable and deployment integration remain to validate). The process boundary isolates resource/termination faults, not a full security sandbox.

## Required acceptance before untrusted or native output reaches Viewer

1. Versioned, bounded request/result envelope: correlation ID, exact source byte identity, admitted operation, explicit output limits, schema/version, geometry hash and provenance; no trust in worker-provided path or unchecked success flag. Private staging; no CAD paths in exported diagnostics. No binary/JSON format selected yet.
2. Process containment before execution, no unsupported fallback; bounded time, cancel/close terminates tree and confirms terminal state, retained handle, no child leak; enforce admission independently of UI cancellation.
3. B6 memory policy: distinct lifetime resident peak and job commit; no substitution; qualify actual net10 Worker workload and native denial, missing metric or denied allocation blocks success. Existing B6 proposed 512 MiB bounds are not silently adopted as a proven mesh budget; use Owner/Senior approved measured policy. Keep 1 MiB intake and fixture admission unchanged until separate authorization.
4. Fail-closed response validation: reject malformed/oversized/truncated/stale/mismatched payload, wrong exit/status, incomplete tree cleanup, missing provenance or invalid canonical face binding. No publication before validated result and terminal proof; old view must not reappear after cancel. DR6-N04 independent geometry oracle and DR6-N03 face mapping are mandatory before external geometry acceptance.
5. Test matrix: successful T001; supported dense T002 only within measured budgets; exact controlled rejection; timeout, cancellation, Viewer close, worker crash, child escape attempt, setup failure, managed/native denial, oversized response, correlation mismatch, cleanup/next request; no renderer/graphics reference in Worker. Test-only mock before any external backend. Physical Windows 10 and net10 evidence required before declaring DR2-N05 closed.

## Next execution gate

A01 design audit complete; implementation NOT STARTED. Next proposed A01-S02 [VERIFY]: pin B6 shared supervisor source/actual project graph and net10 qualification plan; define minimal bounded transport and executable placement, decide whether extraction is feasible without modifying legacy paths. Then isolated test-only implementation [NEW BUILD] only if justified. DR06 A02 independent conformity validator may be designed while isolation remains open; no external native engine or geometric admission expansion until DR2-N05 and DR6-N01–N04, M7 gates satisfied. Product NOT READY; G4/G5 HOLD; M9/M11/M12 and PV02 findings unchanged. No merge authorization for this new PR.
