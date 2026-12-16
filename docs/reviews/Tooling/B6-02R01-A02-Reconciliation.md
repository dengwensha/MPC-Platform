# B6-02R01-A02 — Final evidence and documentation reconciliation

Date: 2026-12-16 Europe/Istanbul. Evidence only; DO NOT MERGE to main or PR #147.

Start: 83bf38b353f3e9647ab8e2ed901751cf2cc0fa21. A01 closing CI 49789328304: success. Reviewed evaluator 2d730de263d3fefc7bd730923704342d277d3d76; original evidence 6db634b1537d34f7f696113da1826afeef24350c.

## T5 — Peak differences

Computed from original Assessment.json trial bytes, current minus baseline. MB = 1,000,000 bytes. Percent = negative of recorded reduction. Positive means regression. Mean percent is arithmetic mean of trial percentages, not ratio of aggregate bytes.

### Linux

| Input | Trial 1 MB | Trial 1 % | Trial 2 MB | Trial 2 % | Mean MB | Mean % |
|---|---:|---:|---:|---:|---:|---:|
| 0_S26352_0700_01_9001.STEP | -7.586 | -7.931 | -8.417 | -8.828 | -8.002 | -8.380 |
| 1_S26352_0300_05_2201.STEP | 0.963 | 1.491 | -0.819 | -1.263 | 0.072 | 0.114 |
| 2_S26352_0300_05_2210.STEP | -3.613 | -4.381 | -3.391 | -4.125 | -3.502 | -4.253 |
| 3_S26352_0300_05_2118.STEP | 1.937 | 3.030 | 2.552 | 4.031 | 2.245 | 3.530 |
| 4_S26352_0300_05_2114.STEP | 2.056 | 3.217 | 2.576 | 4.050 | 2.316 | 3.633 |
| 5831 CAU-1_4.stp | -2.261 | -3.105 | -0.082 | -0.114 | -1.171 | -1.609 |
| BACK PLATE.STEP | -23.106 | -16.285 | -20.038 | -14.141 | -21.572 | -15.213 |
| BACK_PLATE_ORIGINAL.STEP | -39.821 | -20.903 | -40.956 | -21.449 | -40.389 | -21.176 |
| CAVITY BASE.STEP | -29.663 | -16.126 | -39.408 | -20.324 | -34.535 | -18.225 |
| CAVITY STEEL.STEP | -37.257 | -19.238 | -37.040 | -19.098 | -37.149 | -19.168 |
| CORE BAS.STEP | -46.588 | -19.393 | -52.130 | -21.750 | -49.359 | -20.572 |
| CORE STEEL.STEP | -83.689 | -25.379 | -82.072 | -24.651 | -82.881 | -25.015 |
| P01-R01-Prismatic.STEP | 1.528 | 2.798 | 1.130 | 2.060 | 1.329 | 2.429 |
| P01-R02-InternalBoundaries.STEP | -0.471 | -0.747 | -1.954 | -3.092 | -1.212 | -1.919 |
| P01-R03-CurvedSurfaces.STEP | -117.170 | -24.752 | -136.704 | -28.530 | -126.937 | -26.641 |
| T001_PRISM.step | 0.528 | 0.987 | 0.623 | 1.164 | 0.575 | 1.076 |
| T002_SPHERE.step | 0.070 | 0.132 | 0.229 | 0.437 | 0.150 | 0.285 |
| T003_CYLINDER.step | 0.631 | 1.194 | 0.508 | 0.961 | 0.569 | 1.077 |
| T101_BASIC_POCKET.step | 1.249 | 2.280 | 1.208 | 2.206 | 1.229 | 2.243 |
| T103_MULTIPLE_ISLANDS.step | -2.277 | -3.568 | -2.839 | -4.380 | -2.558 | -3.974 |

### Windows-public

| Input | Trial 1 MB | Trial 1 % | Trial 2 MB | Trial 2 % | Mean MB | Mean % |
|---|---:|---:|---:|---:|---:|---:|
| P01-R01-Prismatic.STEP | 0.741 | 1.858 | 0.950 | 2.389 | 0.846 | 2.124 |
| P01-R02-InternalBoundaries.STEP | 4.682 | 9.269 | 4.878 | 9.718 | 4.780 | 9.494 |
| P01-R03-CurvedSurfaces.STEP | -150.131 | -28.265 | -151.093 | -28.412 | -150.612 | -28.338 |
| RU-QuarterCone.step | 0.279 | 0.738 | 0.270 | 0.715 | 0.274 | 0.727 |
| T001_PRISM.step | 0.709 | 1.842 | 0.803 | 2.092 | 0.756 | 1.967 |
| T002_SPHERE.step | 0.422 | 1.128 | 0.315 | 0.841 | 0.369 | 0.984 |
| T003_CYLINDER.step | 0.754 | 1.995 | 0.373 | 0.983 | 0.563 | 1.489 |
| T101_BASIC_POCKET.step | 0.946 | 2.377 | 1.266 | 3.186 | 1.106 | 2.782 |
| T103_MULTIPLE_ISLANDS.step | 4.297 | 8.127 | 3.985 | 7.500 | 4.141 | 7.814 |

Linux: 12 both reduced, 7 both increased, 1 mixed. Windows public: 1 both reduced, 8 both increased. Windows positive changes range 0.270336–4.878336 MB; fixed overhead is a plausible hypothesis, not established attribution. No inference to real Worker or Windows20. T5 numerical reconciliation complete.

## T6 and gate disposition

Senior counter-report (2026-12-16, TR01/SR01) explicitly confirms §45 incremental startup and stopping recommendation. Original full §45–49 text was not located in accessible repository paths, issue/PR comments or project/library search. T6 remains open for primary-source reconciliation; do not claim independent verification. Owner D01–D04 approved: conditional allocation tradeoff, incremental startup, one optional optimization round outside critical path, B6-03 design authorization. T3 dictionary mutation remains product PR prerequisite. B6-02 overall CONDITIONAL pending remaining context and reviewer disposition. B6-03 design may proceed under D04, without product acceptance; B6-01 HOLD, real Worker unverified, M2 NO-GO. No new measurement, source change or historical archive alteration.
