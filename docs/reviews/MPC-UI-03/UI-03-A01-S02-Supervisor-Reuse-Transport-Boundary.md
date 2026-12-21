# MPC-UI-03-A01-S02 — Shared Supervisor Reuse & Transport Boundary [VERIFY]

Date: 2026-12-21 Europe/Istanbul. Start/Reviewed: 0ae7f0450ad41d064ced9607fdd7cd01d12d7dca; branch feature/MPC-UI-03-A01-worker-isolation, PR #178. Closing delivery: commit containing this document. S01 exact-head run 50714929830 success (merge checkout b1a365f5e1171374f24f4806d56890a921692ec8, zero content delta); Release 0 compiler warnings/errors, 2298/2298 full regression from logs. No source or test mutation in S02.

## B6 source pin and capability boundary

Experiment branch experiment/B6-03R03-P3R-A01-atomic-launch remains identical to 324b1981edac7a2cfd007787499b4ea39980ac46 (verified GitHub compare). Source pins (Git blob IDs, not SHA256):
- tools/ci/B6P3/Library/B6P3.Library.csproj e6086ac4f03c6629f5afa66a83f40f2553fe5df0 (netstandard2.0, no package references).
- tools/ci/B6P3/Library/Lease.cs f1dd89021323262f47a80fe7e2e619176049b02f.
- tools/ci/B6P3/Client/B6P3.Client.csproj 9d953f515c247ecaf4b3ad6d19b163c3a167d403 (net48/net8.0 x64 only).
- tools/ci/B6P3/Recovery-Protocol.md cadfb35f1dcfad41eca8ade0cf4976899bffb3bf.
- .github/workflows/b6-p3-supervisor.yml 9547e34a3f9639e93d1600648da1c0861e7dec5d.
B6 experiment run 50058824900 job 154323955119 success; recorded 22/22 synthetic scenarios. This is not .NET 10 qualification or a product safety proof.

| Capability | Source evidence | Reuse decision |
|---|---|---|
| Admission | process-local reservation, dedicated named mutex owner, reject old named job | Reuse, preserve one canonical application admission key; no random per-request key bypass |
| Launch | job-list attribute + suspended create, verify membership/active count before resume, no assignment fallback | Reuse exact source first |
| Close | kill-on-close job, no breakaway flags, retained process handle, explicit terminal tree proof | Reuse behavior, no claim of arbitrary native failures covered |
| Recovery | old job rejected even if empty; read-only inspect, independent recheck, no force unlock | Preserve quarantine; no automatic retry or foreign PID termination |
| Timeout/cancel | WaitWorkerTerminal holds lifecycle lock during synchronous wait; Dispose also locks | Not a ready-made UI cancellation API. Own lease on one background controller; short bounded waits/observation with total monotonic deadline; cancel/timeout/close enters terminal cleanup there, never block Dispatcher or issue concurrent Dispose behind long wait. Need explicit timeout classification and test. |
| Memory | TryAcquire sets only KILL_ON_JOB_CLOSE; no job commit cap installed; no resident lifetime metric collection | Missing. B6 C1/C2 approved policy and real workload qualification needed; do not infer memory enforcement from structs or kill-on-close |
| Launch safety | Start accepts raw executable/argument string; test hooks public | Test-only replay allowed; production path requires fixed verified executable, trusted canonical quoting/paths, no exposed fault hooks; same-session cooperative scope, no security sandbox/ACL claim |

Recommendation: one shared supervisor source, no second independent implementation. S03 test-only qualification may import only the pinned source and test harness in an isolated experiment directory, with exact source identity, rather than merge B6 experiment or reference SOLIDWORKS Host. Keep original B6 branch and its runtime/test coverage unchanged. Any future adoption/extraction into product shared library belongs to coordinated B6/UI work, not this audit. The net8 product Worker is not retargeted.

## Proposed transport boundary (design only, no format implementation)

One admitted request, one fresh dedicated child process, one terminal result. Keep existing STEP admission and byte cap (1,048,576 bytes) unchanged; capture/stage a stable bounded copy and calculate expected SHA256 over those exact bytes in the controller, without parsing CAD in UI. Worker consumes the staged bytes and verifies correlation/source. Private per-request staging controlled by the parent; fixed filenames, no arbitrary worker-returned output paths, not a security boundary against malicious same-account code. Do not expose raw CAD paths or exception contents. No publication until exit/status consistency, process tree terminal proof, bounded structural decode and provenance checks. Cancel/timeout invalidates result even if it arrives later; stale results cannot replace latest view.

Small versioned envelope: request ID (fresh nonempty), operation (only approved prototype), source SHA256, input byte count; result repeats ID/source and status, diagnostic code, exact payload length/hash, schema/version, profile; success alone insufficient. Mesh payload includes units/frame, revision, ordered positions/indices/normals/face ordinals, canonical/source face links, producer provenance and existing ordered content hash. Expected source identity and request identity are parent-owned, not supplied by response alone. Transport identity and geometry identity remain separate; no proof of geometric validity from digest. Use bounded parsing and constructor validation, reject unknown versions, duplicates/unexpected fields, nonfinite values, invalid counts/indices, invalid provenance, malformed/truncated or extra bytes; fail on size before full allocation. DR6-N03/N04 independent mapping/geometric validation is still required for external output.

Current MeshSnapshot dense limits are 65,536 positions and 131,072 triangles. At dense cap, double XYZ positions + normals = 2 x 65,536 x 24 = 3,145,728 bytes; Int32 triangle indices = 131,072 x 3 x 4 = 1,572,864 bytes; Int32 face ordinals = 131,072 x 4 = 524,288 bytes; raw arrays total 5,242,880 bytes (5 MiB). Excludes face links, metadata, decoding allocations and serialization. This is a calculation from current bounds, not a measured process/resource limit. S04 should compare a bounded fixed-layout binary mesh payload + small metadata envelope against bounded JSON using T001/T002; choose and test exact wire limits before implementation. Do not treat T001-specific schema 3 StepMeshEvidence reader as general transfer validation.

## Execution order and acceptance

- S03 [NEW BUILD test-only]: qualify pinned B6 supervisor on .NET 10 x64 Windows runner, same source and production-free harness; replay 22 known synthetic cases or prove exact parity of adapted launcher, report runtime/source hashes, launch/terminal/recovery behaviors and no fallback; then address cancellation qualification separately. Windows 10 physical validation remains later.
- S04 bounded versioned transport; exact positive/negative tests including count/overflow, malformed payload, source/correlation mismatch, status mismatch and cancellation.
- S05 isolated mock/managed mesh Worker; no external engine, no allowlist/cap expansion.
- S06 actual process failure, timeout/close, memory policy and terminal/evidence validation; coordinate B6 for missing containment and native denial; no closure on synthetic-only evidence.
- S07 Viewer integration and DR2-N05 closure review only after all required evidence.

No actual supervisor, runtime migration, dependency, renderer, application or transport changes in S02. DR2-N05 open; DR6-N01–N04, M7/M9/M11/M12, G4/G5 and prior open findings remain open. #156 draft, main unchanged. No new merge authorization.
