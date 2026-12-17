# B6-ADR-R01-001 — Memory Budget Contract (C1)
2026-12-17 Europe/Istanbul. R00 PROPOSED; owner and independent Senior approval pending. DOCS ONLY.
Start ee16886bb8ea60297b5e5172b4517685738d6659; main 3dc27076e226f02edf8e44ffab9de879bd965d2e.
Sources: ER01/TM01 S03/S04/S06/S10, ER-02/03/04/06/07; MD01; #141 §40; Senior F03. Historical D01–D04 remain unchanged.

## Verified current source
At main 3dc2707:
- src/MPC.Host.SolidWorks/Worker/WorkerProcessLauncher.cs blob de5ecff4e8ffeb9bff2deadd172a6c9b27b89eb9 validates paths then delegates process start.
- SystemProcessStarter.cs (same directory) blob f8450419a93abd768090d24c3f791911ce5c1ca2 uses Process.Start; no suspended-start containment in this path.
- WorkerProcessCompletionObserver.cs blob 9f4508369560e242201d20a85f6c9709e0f0ca55 waits positive timeout then best-effort terminate/wait 5000ms; no memory guard.
- tools/ci/B6CaptureProbe/Program.cs blob d9edbbb4a0bffec6e06dea28f3316701f5d8ef06 records WorkingSet64, PeakWorkingSet64, managed heap and allocation separately; lifetime peak includes setup and preceding probes. This is probe evidence, not actual Worker acceptance.

## Proposed decision: two independent constraints, no silent metric substitution
1. Preserve historic resident acceptance: actual dedicated Worker lifetime peak working set <=536870912 bytes (512 MiB, inclusive), measured from process launch through confirmed exit, including startup, capture, serialization and cleanup. R03 objective <=429916160 bytes (410 MiB, approximate 20% headroom); objective separately reported, not a replacement hard limit. No baseline subtraction. One fresh dedicated Worker per admitted capture is proposed, subject to C3; no unmeasured child process allowed. Final peak must be captured reliably before handle release; inability to establish peak blocks acceptance.
2. Independent proposed Windows containment cap: job-wide committed memory <=536870912 bytes, including Worker and any permitted descendants. Windows JobMemoryLimit / JOB_OBJECT_LIMIT_JOB_MEMORY candidate; this controls commit, not working set. Same numeric ceiling is a new conservative proposal, not historical acceptance or measured feasibility. Do not raise either cap automatically. If commit cap prevents valid workload, return to owner/Senior with measured tradeoff; no silent metric change.
3. Resident peak is an acceptance check, not a guaranteed instantaneous OS hard RSS cap. Sampling can miss excursions; use OS lifetime high-water evidence and validate completeness. Job cap alone does not prove resident pass. A denied allocation may occur without process termination or peak exceeding cap. Do not rely on exit code, OOM text or best-effort notification alone to assert no breach. C2 must specify reliable violation/failure disposition; unresolved detection blocks release.
4. Install containment before user code/capture can run (suspended creation/assignment/resume candidate), fail closed if unsupported or assignment fails. No unguarded fallback. Keep OS-specific implementation outside canonical geometry/contracts; exact placement reserved for C4. Existing unrelated import paths unchanged until separately approved. No new product project or API in this ADR.
5. Diagnostics: raw bytes, metric name, scope, OS/runtime version, process identity, timestamps, peak working set, peak job commit, sampled private bytes, GC heap and total allocated bytes separately; never equate MB with MiB or allocation with resident RAM. No raw CAD or sensitive paths in shared evidence. No forced production GC or trimming to manufacture a pass.

## Alternatives
Working-set-only polling: insufficient containment and may miss transient peaks. GC heap hard limit: excludes native allocations/other process memory. Job commit only: enforceable candidate but changes historic resident metric if used as substitute. Dual independent criteria preserve historic acceptance and add conservative containment; feasibility and failure detection remain unverified.

## Draft verification candidates (not executed)
VM-C1-01 exact integer byte boundary: below/equal/above each limit, independent decisions.
VM-C1-02 actual Worker cold startup through exit high-water evidence; missing/invalid metric blocks acceptance.
VM-C1-03 native and managed commit pressure; denied allocation even if peak <=cap; prove no accepted output (C2 dependency).
VM-C1-04 containment setup failure, launch race, existing parent job restrictions, descendant escape and handle cleanup; no unguarded execution.
VM-C1-05 private Windows20 and R03 repetitions on approved 16GB environment; both metrics per trial, report 410 MiB separately; public9/Linux probe not substitute.
VM-C1-06 shared/resident memory vs commit divergence, transient peaks, result serialization and cleanup; neither metric substitutes for other.
All NOT RUN; IDs provisional until VM register. No new numerical time criterion; historical experiment bounds stay separate.

## External API reference (read 2026-12-17)
https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_extended_limit_information
https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_basic_limit_information
https://learn.microsoft.com/en-us/dotnet/api/system.diagnostics.process.peakworkingset64
These describe API semantics, not MPC implementation proof.

## Disposition
F03 proposed resolution, not CLOSED. Owner decision requested on dual criteria and new commit cap. C2–C4 pending; no enforcement product implementation, no CI/build/physical test. T3 open, #147 DO NOT MERGE, M2 NO-GO. Independent re-review required before closure.
