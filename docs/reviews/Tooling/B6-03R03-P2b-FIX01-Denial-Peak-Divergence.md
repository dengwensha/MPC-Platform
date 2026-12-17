# P2b-FIX01 — Native denial and peak-accounting divergence
2026-12-17. Original head 51b73f27cbb140880dba93e805e0540fb80ed697 run 50047578682 FAIL artifact 17112665890 provider SHA256 18d97187038e058033ad2b609517a73a9514487802f2c730b899080454594f81. FIX01 head 34b883d195ef6f502f58980d9d4c3599620119ac run 50050058196 FAIL job 154293901241; build and evidence publication PASS. Artifact 17115510924 provider SHA256 6b1d9704aa38567e9159d54178821ae750b3face4bf76e0557be90977a17ed1e (metadata verified, archive not independently downloaded in this check). Numeric evidence extracted from actual CI job JSON.
## FIX01 capped trials (bytes)
| Metric | Trial 1 | Trial 2 |
|---|---:|---:|
| Configured job limit |536870912|536870912|
| Native payload committed successfully |520093696|520093696|
| Initial private commit |10956800|10977280|
| Before rejected call private commit |532066304|532090880|
| After rejected call private commit |532066304|532090880|
| Before rejected call job peak |532066304|532090880|
| After rejected call job peak |540471296|540495872|
| Peak pagefile counter after rejected call |540471296|540495872|
| Resident peak |545886208|545923072|
| After free private commit |10956800|10977280|
| Win32 error |1455|1455|
| Process exit |42|42|
Both 62 successful 8MiB allocations, 63rd denied, all allocations freed, GC available 402653184 bytes, no GC collections. Job peak increments 8404992 bytes in both failed allocation calls while endpoint private commit and working set do not increase. Child query limit/flags match parent. Parent retained-handle peak agrees. Both uncapped controls complete 80 chunks/640MiB; no denial; cleanup valid. DenialControlsPassed=true, PhaseSamplesComplete=true, StrictPeakCriterionPassed=false.
## Interpretation and decision boundary
The divergent peak starts within the failed VirtualAlloc call, not after free or reporting. Consistent with attempted-charge peak accounting; kernel-internal causal mechanism and possible transient commitment not independently established. End-point private commit is not a lifetime aggregate Job commit measurement. Resident peak actually exceeds 512MiB in both capped synthetic runs, independently of the failed-call peak divergence. Do not equate commit cap to resident cap. No tolerance, no cap increase, no change to strict oracle. E3 native denial observed but strict budget criterion FAIL; E3 HOLD pending independent interpretation and explicit policy decision. Do not rerun unchanged experiment merely for a green status. P3-R independent work may proceed. G4/G5 HOLD M2 NO-GO. No product change; main f7f6432c55fbac1ca933c470bcf2915c37d65c47 unchanged.
