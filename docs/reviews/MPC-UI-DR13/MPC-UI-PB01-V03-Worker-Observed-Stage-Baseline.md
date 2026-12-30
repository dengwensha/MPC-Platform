# MPC-UI-PB01-V03 — Real Worker and observed-frame stage evidence [VERIFY]

Date: 2026-12-30 (Europe/Istanbul). Start/reviewed V02 `b4a3cf9c59d68d0d1436516e5763e7af77cbdc84`. Renderer 52545993457 and Full Validation 52545993381 completed successfully; tested merge `eb8b6003a7f31c9c23fc94911711e8c895b88f0c` tree equal to head. PR #185 remains draft; Foundation #156 and main unchanged.

## V02 reviewed evidence

Renderer step-mesh job 162575724614 emitted 4 exact-source records and PB01_V02_WARM_SCOPE_PASS, 480 raw samples, 10 warmups/30 repetitions. Milliseconds converted using recorded 10,000,000 ticks/s (Windows Server 2022, .NET 10.0.16, four logical processors):

| Cone | Deviation median | Profile normal median | Null normal median | Parent audit median | Parent audit p95 |
|---|---:|---:|---:|---:|---:|
| 45° Z | 0.4376 | 0.7492 | 0.7532 | 3.7462 | 6.9351 |
| 45° oblique | 0.9838 | 1.9992 | 1.6898 | 6.0348 | 22.4449 |
| 5° Z | 0.2727 | 0.4710 | 0.4737 | 3.3491 | 18.0612 |
| 5° oblique | 1.2611 | 2.5670 | 2.1594 | 7.3958 | 50.2142 |

All existing root-cell counts and source/profile/content/binding identities preserved. Tail variation and process-wide GC observations are not causal attribution. No hardware or product latency claim. DR13-N04 warmed timing evidence now exists in CI; independent review/disposition remains pending.

## V03 bounded slice

Use the existing real Viewer–Worker integration probe and packaged entry path for the four exact conical sources; no new executable, product code, profiles, payloads, fixtures, or acceptance behavior. Clocks are monotonic elapsed ticks recorded around:
- Bounded file capture; staging (directory creation + request staging); fresh-process WorkerLifecycle.Run (process/lease/supervision/terminal observation, not child producer-only or pure transport).
- Parent reference import and identity; header/payload file opening plus envelope verification; cone decode; independent parent audit.
- LoadStepAsync elapsed and load-to-observed mesh/render-statistics elapsed for successful recovery and packaged entry. Polling includes dispatcher/scheduling and up to polling cadence effects; not GPU execution or exact first rendered frame latency.

Successful parent read record binds case, source/profile/content/binding, triangles, source/payload bytes, parent and Worker PID, frequency and seven durations. The two held/cancelled valid reads still count as parent reads, not publications. The wrong-geometry and corrupt results are excluded by the existing rejection gates. Keep 3 valid read records and exactly 1 observed-recovery record per cone in the current CI lifecycle; 1 read and 1 observation per cone in the existing packaged auto-close entry. CI checks identity, count, positive samples and monotonic load/observation relationship; no numerical timing limit. Existing CI evidence and all lifecycle, negative, hash and package gates retained. New logging occurs only in independent integration probe, outside camera-loop execution.

The measurements reuse existing lifecycle runs; they are not a 30-repetition benchmark, do not claim warmed Worker startup, and do not include separate child producer, adapter/upload, trim-only, cleanup or resource peaks in these stage fields. No summing nested clocks or subtracting unrelated stages. Existing driver marker distinguishes software CI and hardware; this CI is not physical validation. Remaining baseline: paired instrumentation overhead, resource caps/measurements, camera verification counters, larger fixture workloads and real GPU repeated hardware runs. DR12-N05/N06 and other open findings retained, policy decisions and product/performance HOLD. No merge.
