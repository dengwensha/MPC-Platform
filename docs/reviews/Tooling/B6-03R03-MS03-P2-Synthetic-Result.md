# B6-03R03 MS03 P2 synthetic Job/GC result
2026-12-17. Owner O3/O6 authorized isolated prototypes, not production limits.
Run https://github.com/dengwensha/MPC-Platform/actions/runs/50008032393; job 154150298187; exact SHA 58aa120b12ea43ffab1e2f7e83637de835dfd477; artifact 17095055473; provider ZIP digest 4bf6561e4a78d6b83c1b970a2af830c877b1c2c08f06ca0d21f4df364ef1afcc (ZIP bytes not independently downloaded). CI success and log JSON parsed. All six trials observed; pre-CLR assignment and post-exit resident/commit reads succeeded.
- Unlimited synthetic allocation: 64 x 8 MiB, exit 0 twice.
- 512 MiB Job default GC: reported 384 MiB, 47 chunks, managed OOM/42 twice, job commit below 512 MiB.
- 512 MiB Job explicit GC 320 MiB: reported 320 MiB, 39 chunks, managed OOM/42 twice.
N02 synthetic interaction confirmed, not full closure. Lower memory reflects lower completed work, not performance improvement. No production GC value chosen. N03 managed failure observable in this synthetic harness; native denial and production catch paths still open. P1 resident feasibility extended to normal/managed OOM exit on synthetic net8 child, not actual Worker or forced termination. P2 real R03 paired unrestricted/limited measurements and private20 remain required. G4/G5 HOLD; M2 NO-GO.
## Exact log measurements
```json
{
  "Experiment": "P2-SYNTHETIC",
  "Sha": "58aa120b12ea43ffab1e2f7e83637de835dfd477",
  "OS": "Microsoft Windows NT 10.0.20348.0",
  "Runtime": "8.0.34",
  "Architecture": "X64",
  "Scope": "Synthetic retained byte arrays; no R03 or real Worker; 320 MiB explicit candidate only",
  "Outcome": "ALL_TRIALS_OBSERVED",
  "Trials": [
    {
      "Mode": "unlimited",
      "AssignedBeforeClr": true,
      "ExitCode": 0,
      "ElapsedMs": 352,
      "ResidentOk": true,
      "ResidentError": 0,
      "ResidentPeakBytes": 564637696,
      "JobOk": true,
      "JobError": 0,
      "JobCommitPeakBytes": 554668032,
      "ProcessCommitPeakBytes": 554668032,
      "Child": {
        "Runtime": "8.0.34",
        "ServerGC": false,
        "InitialAvailableBytes": 17174360064,
        "FinalAvailableBytes": 17174360064,
        "ExplicitGcHex": null,
        "AllocatedChunks": 64,
        "AllocatedPayloadBytes": 536870912,
        "Outcome": "COMPLETED",
        "Gen0": 3,
        "Gen1": 3,
        "Gen2": 3,
        "ElapsedMs": 189
      },
      "Outcome": "OBSERVED"
    },
    {
      "Mode": "job-default",
      "AssignedBeforeClr": true,
      "ExitCode": 42,
      "ElapsedMs": 267,
      "ResidentOk": true,
      "ResidentError": 0,
      "ResidentPeakBytes": 421588992,
      "JobOk": true,
      "JobError": 0,
      "JobCommitPeakBytes": 408846336,
      "ProcessCommitPeakBytes": 408846336,
      "Child": {
        "Runtime": "8.0.34",
        "ServerGC": false,
        "InitialAvailableBytes": 402653184,
        "FinalAvailableBytes": 402653184,
        "ExplicitGcHex": null,
        "AllocatedChunks": 47,
        "AllocatedPayloadBytes": 394264576,
        "Outcome": "MANAGED_OOM",
        "Gen0": 3,
        "Gen1": 3,
        "Gen2": 3,
        "ElapsedMs": 157
      },
      "Outcome": "OBSERVED"
    },
    {
      "Mode": "job-explicit-320",
      "AssignedBeforeClr": true,
      "ExitCode": 42,
      "ElapsedMs": 236,
      "ResidentOk": true,
      "ResidentError": 0,
      "ResidentPeakBytes": 354426880,
      "JobOk": true,
      "JobError": 0,
      "JobCommitPeakBytes": 341069824,
      "ProcessCommitPeakBytes": 341069824,
      "Child": {
        "Runtime": "8.0.34",
        "ServerGC": false,
        "InitialAvailableBytes": 335544320,
        "FinalAvailableBytes": 335544320,
        "ExplicitGcHex": "14000000",
        "AllocatedChunks": 39,
        "AllocatedPayloadBytes": 327155712,
        "Outcome": "MANAGED_OOM",
        "Gen0": 3,
        "Gen1": 3,
        "Gen2": 3,
        "ElapsedMs": 130
      },
      "Outcome": "OBSERVED"
    },
    {
      "Mode": "unlimited",
      "AssignedBeforeClr": true,
      "ExitCode": 0,
      "ElapsedMs": 307,
      "ResidentOk": true,
      "ResidentError": 0,
      "ResidentPeakBytes": 564641792,
      "JobOk": true,
      "JobError": 0,
      "JobCommitPeakBytes": 554659840,
      "ProcessCommitPeakBytes": 554659840,
      "Child": {
        "Runtime": "8.0.34",
        "ServerGC": false,
        "InitialAvailableBytes": 17174360064,
        "FinalAvailableBytes": 17174360064,
        "ExplicitGcHex": null,
        "AllocatedChunks": 64,
        "AllocatedPayloadBytes": 536870912,
        "Outcome": "COMPLETED",
        "Gen0": 3,
        "Gen1": 3,
        "Gen2": 3,
        "ElapsedMs": 187
      },
      "Outcome": "OBSERVED"
    },
    {
      "Mode": "job-default",
      "AssignedBeforeClr": true,
      "ExitCode": 42,
      "ElapsedMs": 254,
      "ResidentOk": true,
      "ResidentError": 0,
      "ResidentPeakBytes": 421580800,
      "JobOk": true,
      "JobError": 0,
      "JobCommitPeakBytes": 408850432,
      "ProcessCommitPeakBytes": 408850432,
      "Child": {
        "Runtime": "8.0.34",
        "ServerGC": false,
        "InitialAvailableBytes": 402653184,
        "FinalAvailableBytes": 402653184,
        "ExplicitGcHex": null,
        "AllocatedChunks": 47,
        "AllocatedPayloadBytes": 394264576,
        "Outcome": "MANAGED_OOM",
        "Gen0": 3,
        "Gen1": 3,
        "Gen2": 3,
        "ElapsedMs": 145
      },
      "Outcome": "OBSERVED"
    },
    {
      "Mode": "job-explicit-320",
      "AssignedBeforeClr": true,
      "ExitCode": 42,
      "ElapsedMs": 233,
      "ResidentOk": true,
      "ResidentError": 0,
      "ResidentPeakBytes": 354435072,
      "JobOk": true,
      "JobError": 0,
      "JobCommitPeakBytes": 341061632,
      "ProcessCommitPeakBytes": 341061632,
      "Child": {
        "Runtime": "8.0.34",
        "ServerGC": false,
        "InitialAvailableBytes": 335544320,
        "FinalAvailableBytes": 335544320,
        "ExplicitGcHex": "14000000",
        "AllocatedChunks": 39,
        "AllocatedPayloadBytes": 327155712,
        "Outcome": "MANAGED_OOM",
        "Gen0": 3,
        "Gen1": 3,
        "Gen2": 3,
        "ElapsedMs": 128
      },
      "Outcome": "OBSERVED"
    }
  ]
}
```
