# MPC-UI-03-A01-S06-S04 — Memory exhaustion and controlled failure [HARDEN]

Start: 9904b1f0197dc52072fceb5b664f912fb6960028. S03 CI runs 50744560427, 50744560389, 50744560411 passed; candidate / CI checkout 4ea9fe702a2f68c15f71c4b210e537aaa8a216a0 have identical contents. Existing policy boundary and nine actual capped samples passed; full regression 2298/2298 (separate three-test corpus execution also passed).

Goal: exercise actual allocation denial with the owner-approved 512 MiB job commit cap, keep nonzero-exit output unpublished, prove terminal cleanup, readmission and exact T001 recovery after each denial.

Two explicit experimental CLI modes, independent of STEP bytes: one oversized managed byte array and one native reserve+commit request (no page touching). Ordinary small allocations precede each attempt. Native code accepts only specified Windows resource-denial errors; managed OOM must return its distinct exit; success, timeout, unrelated error or missing resource evidence fails CI. Both attempts use existing capped lifecycle and terminal peak/limit acceptance, and require absence of result header/payload. Successful recovery verifies T001 content hash and triangle count. Existing nine sample and regression gates retained.

Limits: the managed runtime may independently refuse allocations; this is not proof of the OS cause for managed OOM. A native denial code does not uniquely identify the system-wide versus job-specific commit source; exact job-limit readback supplies the containment evidence. Probe tests one bounded request of each kind; not general native tessellator behavior, recovery from arbitrary OOM or production security clearance. No GC numeric limit, production/Viewer/B6 mutation, dependency update, or uncontrolled fallback. DR2-N05 remains open in product scope. New CI pending.

## FIX01 — Separate negative denial evidence from result acceptance

Failed candidate 344499112d18118c01e7fd341a15cd75fd4c25ff; run 50746025648, job 156591894320. Build succeeded; all nine earlier capped samples and managed OOM denial (exit 6) / recovery passed. The native exit satisfied the expected Win32 denial check, then the strict result-acceptance policy rejected its measured job commit peak (RESOURCE_JOB_COMMIT_LIMIT). No raw peak or native exit was emitted before throwing; the exact numbers and the accounting mechanism are therefore unverified.

Retain the strict policy, limit installation/readback, exact native exit allowlist, and all normal/recovery acceptance unchanged. The native fault-only branch may record an already rejected, nonzero-exit observation with RESOURCE_JOB_COMMIT_LIMIT as negative evidence, only if the result files are absent and terminal cleanup/readmission and exact T001 recovery pass. Missing evidence, resident excess, limit mismatch, unexpected exit or publication still fails CI. Emit raw peaks, exit and exact rejection before result acceptance. This does not accept a mesh that exceeded the memory policy.

Open follow-up: reconcile native denial peak accounting with actual committed usage; a denied request with a reported above-limit peak does not prove the hard cap never permitted a transient excess. Do not mark that claim verified, even if controlled-failure CI passes. No production or B6 change. New CI pending.
