# B6-03R03 MS03 P1 — scoped result
17 December 2026. Owner O2/O6 approved in OD03. No product acceptance.

Run https://github.com/dengwensha/MPC-Platform/actions/runs/50006180311, job 154144129523, experiment SHA b46a75dfe6e5892900fdbea4846ea275ad06b426, artifact 17092588796, artifact ZIP SHA256 c512820edd8430bd46cb8f1a6f0a62e82478c9b642c54feee6044449f2b48053 (provider metadata; ZIP contents not independently downloaded). Log JSON independently parsed below. 6/6 normal exits, 30 live samples, six successful post-exit resident reads, each >= maximum live peak, six positive job commit observations. N01 synthetic feasibility SCOPED PASS. Keep resident metric pending actual .NET 8 Worker confirmation; 512 MiB resident criterion, separate proposed commit cap and 410 MiB R03 objective unchanged. No GC setting approved. P1 used PowerShell/.NET 10 synthetic child, no job cap, assigned after CLR initialization but before allocation, one runner OS image. Does not establish peak observability on every supported Windows version or forced termination, nor actual Worker/private corpus acceptance. G4/G5 HOLD. P2 synthetic .NET 8 controlled allocation first, R03 paired corpus experiment remains required; no private data access implied.

## Exact measurement values extracted from CI log
```json
{
  "Experiment": "P1",
  "Sha": "b46a75dfe6e5892900fdbea4846ea275ad06b426",
  "OS": "Microsoft Windows NT 10.0.20348.0",
  "PowerShell": "7.6.10",
  "Runtime": "10.0.15",
  "Runner": "Windows",
  "Architecture": "X64",
  "JobLimit": "none",
  "Scope": "synthetic child; job assignment before test allocation, not before CLR initialization",
  "Outcome": "OBSERVED_IN_THIS_ENVIRONMENT",
  "Trials": [
    {
      "AllocationMiB": 16,
      "JobAssigned": true,
      "ExitCode": 0,
      "Live": [
        {
          "Ok": true,
          "Error": 0,
          "Peak": 103841792,
          "Current": 103841792
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 104009728,
          "Current": 104009728
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 104091648,
          "Current": 104091648
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 104181760,
          "Current": 104181760
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 104316928,
          "Current": 104316928
        }
      ],
      "PostExit": {
        "Ok": true,
        "Error": 0,
        "Peak": 104693760,
        "Current": 102400
      },
      "JobPostExit": {
        "Ok": true,
        "Error": 0,
        "PeakProcessCommit": 55271424,
        "PeakJobCommit": 55271424
      },
      "Outcome": "OBSERVED",
      "Error": null
    },
    {
      "AllocationMiB": 64,
      "JobAssigned": true,
      "ExitCode": 0,
      "Live": [
        {
          "Ok": true,
          "Error": 0,
          "Peak": 166273024,
          "Current": 166273024
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 166420480,
          "Current": 166420480
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 166510592,
          "Current": 166510592
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 166666240,
          "Current": 166666240
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 167858176,
          "Current": 167858176
        }
      ],
      "PostExit": {
        "Ok": true,
        "Error": 0,
        "Peak": 168882176,
        "Current": 106496
      },
      "JobPostExit": {
        "Ok": true,
        "Error": 0,
        "PeakProcessCommit": 115904512,
        "PeakJobCommit": 115904512
      },
      "Outcome": "OBSERVED",
      "Error": null
    },
    {
      "AllocationMiB": 96,
      "JobAssigned": true,
      "ExitCode": 0,
      "Live": [
        {
          "Ok": true,
          "Error": 0,
          "Peak": 206516224,
          "Current": 206516224
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 206610432,
          "Current": 206610432
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 206766080,
          "Current": 206766080
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 206856192,
          "Current": 206856192
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 208486400,
          "Current": 208486400
        }
      ],
      "PostExit": {
        "Ok": true,
        "Error": 0,
        "Peak": 209055744,
        "Current": 102400
      },
      "JobPostExit": {
        "Ok": true,
        "Error": 0,
        "PeakProcessCommit": 156110848,
        "PeakJobCommit": 156110848
      },
      "Outcome": "OBSERVED",
      "Error": null
    },
    {
      "AllocationMiB": 16,
      "JobAssigned": true,
      "ExitCode": 0,
      "Live": [
        {
          "Ok": true,
          "Error": 0,
          "Peak": 106913792,
          "Current": 106913792
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 107008000,
          "Current": 107008000
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 107106304,
          "Current": 107106304
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 107241472,
          "Current": 107241472
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 107331584,
          "Current": 107331584
        }
      ],
      "PostExit": {
        "Ok": true,
        "Error": 0,
        "Peak": 109338624,
        "Current": 106496
      },
      "JobPostExit": {
        "Ok": true,
        "Error": 0,
        "PeakProcessCommit": 55844864,
        "PeakJobCommit": 55844864
      },
      "Outcome": "OBSERVED",
      "Error": null
    },
    {
      "AllocationMiB": 64,
      "JobAssigned": true,
      "ExitCode": 0,
      "Live": [
        {
          "Ok": true,
          "Error": 0,
          "Peak": 162316288,
          "Current": 162316288
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 162430976,
          "Current": 162430976
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 162570240,
          "Current": 162570240
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 162652160,
          "Current": 162652160
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 162807808,
          "Current": 162807808
        }
      ],
      "PostExit": {
        "Ok": true,
        "Error": 0,
        "Peak": 163192832,
        "Current": 106496
      },
      "JobPostExit": {
        "Ok": true,
        "Error": 0,
        "PeakProcessCommit": 112783360,
        "PeakJobCommit": 112783360
      },
      "Outcome": "OBSERVED",
      "Error": null
    },
    {
      "AllocationMiB": 96,
      "JobAssigned": true,
      "ExitCode": 0,
      "Live": [
        {
          "Ok": true,
          "Error": 0,
          "Peak": 206934016,
          "Current": 206934016
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 207024128,
          "Current": 207024128
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 207097856,
          "Current": 207097856
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 207249408,
          "Current": 207249408
        },
        {
          "Ok": true,
          "Error": 0,
          "Peak": 209072128,
          "Current": 209072128
        }
      ],
      "PostExit": {
        "Ok": true,
        "Error": 0,
        "Peak": 209485824,
        "Current": 102400
      },
      "JobPostExit": {
        "Ok": true,
        "Error": 0,
        "PeakProcessCommit": 156721152,
        "PeakJobCommit": 156721152
      },
      "Outcome": "OBSERVED",
      "Error": null
    }
  ]
}
```
