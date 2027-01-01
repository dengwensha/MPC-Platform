# MPC-UI-PB01-V02 — Warm cone stage baseline [VERIFY]

2026-12-29 (Europe/Istanbul). Start/reviewed V01 `6c62e88162bb9587bdfa7708b8ae6cfb0b1566c5`, exact Full Validation 52543480453 PASS; tested merge tree equal to head. Foundation #156 remains draft at `9d127552c395fca3b2ca486a86815eace2c0d06b`; main unchanged. This is the first bounded V02 measurement slice; not a performance or product acceptance.

## Scope and clocks

Four existing exact cone sources (Z/oblique 45° and 5°) in the existing stage-coupled test. Existing three-sample records, assertions, test count and workflow gates are retained. Ten warmup iterations excluded from the recorded set, followed by thirty measured iterations per source/stage; forward/reverse order alternates. There is no forced GC in this diagnostic. Warmup is a protocol, not proof of a particular JIT tier or steady state.

* Deviation: sum of individual lateral-triangle certificate call ticks (not loop wall time).
* Profile normal: same measurement around actual normal certificate calls using the unchanged source profile.
* Null normal: same calls with no explicit angle, diagnostic counterfactual only; not a changed admission policy.
* Parent audit: contiguous elapsed ticks around existing independent reference audit, including captured source verification/import, association/content, surface, trim and binding. Identity equality checked after every invocation. This contains deviation and normals; do not add it to the direct stage measurements or estimate trim by subtraction.

Each record retains source, profile, content and binding hash, triangle/side and cell counts, clock frequency, raw 30-sample arrays, integral median (rounded down), nearest-rank p95 (29th sorted sample), max, runtime/OS version, process architecture, logical CPU count, GC mode/latency and collection count deltas. GC deltas are process-wide observations, not exclusive stage allocations. Timing scope is in-process test only, not Worker transport or renderer latency. No threshold or speedup asserted.

CI checks identity, record cardinality, sample counts, positive ticks, unchanged root cells and recomputes the summary. 4 sources × 4 stages × 30 = 480 measured samples. Existing regression/negative gates remain. This slice adds no test cases, production code, fixture, payload or acceptance changes.

## Remaining V02 / physical baseline

Source capture/import as standalone scope, Worker startup/roundtrip, decode/binding, separate trim where safely instrumentable, adapter and first observed frame, camera counters, resource limits, paired instrumentation overhead, cold runs and actual Hardware GPU measurements are not provided by this slice. No GPU/driver claim. DR13-N04 remains open until evidence reviewed; no other finding closed. DR12-N05/N06, geometry migration and policy decisions retain prior ordering. Product and performance HOLD; no merge.
