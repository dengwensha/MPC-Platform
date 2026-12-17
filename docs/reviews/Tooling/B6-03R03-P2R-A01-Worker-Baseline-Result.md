# E1 P2-R-A01 — Current Worker baseline evidence
2026-12-17. Experiment head 4627f25215e7edab866b33102d0c52904eb05792, product base f7f6432c55fbac1ca933c470bcf2915c37d65c47. CI run 50045506189 SUCCESS, job 154278367496 all steps success. Artifact 17111336255 downloaded, 1932 bytes, ZIP SHA256 independently verified 772966cdaa3460950a0ec958099ac5d1ddbcd2bf3d9e8b004c310ef05e5f91ae matches provider. P2R.json read.
## Raw numeric observations
| Iteration | Mode | Resident bytes | Job commit bytes | Process commit bytes | ms | GC available bytes |
|---|---|---:|---:|---:|---:|---:|
|1|unlimited-plain|257859584|241172480|234618880|2200|not instrumented|
|1|unlimited-hook|255942656|240254976|233619456|2006|17174360064|
|1|job-default|256004096|238796800|232169472|1776|402653184|
|1|job-explicit-320|256069632|238567424|232026112|1884|335544320|
|2|unlimited-plain|256569344|239407104|232861696|1817|not instrumented|
|2|unlimited-hook|256729088|239456256|232833024|1793|17174360064|
|2|job-default|255070208|238686208|232058880|1718|402653184|
|2|job-explicit-320|256106496|240287744|233734144|1815|335544320|
All eight assigned before CLR; post-exit resident and job observations valid, limit readback true, exit3/status2, correlated expected APP-STEP-SEMANTIC-001 rejection, same result fingerprint 05F811CD558BBFD61864694480B4F660463797D5AD50031D6A8C67B9EA87C6AF. Input unchanged SHA256 319DD894747CAF95AC1100C6283B55C014D40AEAC4ECCC00EF54648ADF9AEA12. Six instrumented runs .NET8.0.34 workstation GC, Gen0/1/2 deltas 50/22/4, initial/final available equal. No observed managed OOM. OS Windows NT10.0.20348.0 x64. Worker executable SHA256 E54B3521302CA7ABE75274425F7691646C683970D01686D3EBA2C592BC9D4E61; Worker DLL 734C96F0DBC37572F118625BF398433EFBF6EE0DACB6498F2A554556C8A2D2E2; runtimeconfig 28329CF08F6505E73806B17558B187C02F0C1C516FE47EBFB7A013D082AAA306; hook 49CC6FF48471733FE8D58FAC43EA9C3EFD8E373EF62973C89738DB53B490F036.
## Disposition
Scoped measurement PASS, OBSERVED_BASELINE_ONLY. This is existing AnalyzeModel path terminating at the known R03 semantic precheck rejection; not TargetProducer or T3 capture. No successful machining/geometry acceptance. No GC policy selected; cannot subtract independent peak metrics to infer non-GC commit. Hook comparisons are descriptive, no speedup or overhead bound inferred from two repeats. E1 remains open for same-workload bounded capture experiment, and actual future Worker integration evidence. P2b and P3-R independent experiments can proceed. Main push CI 342 was still in progress at initial verification. G4/G5 HOLD, M2 NO-GO. No merge, no local user PC intervention.
