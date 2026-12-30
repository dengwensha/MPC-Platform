# MPC-UI-PB01-V06 — World-coordinate precision characterization [VERIFY]

2026-12-30 (Europe/Istanbul). Start/reviewed V05 `a0569fbc5f44eac2e5ca59bcbf599024492f2b33`. Renderer 52688813863 and Full 52688813848 PASS; tested merge `11346358d7aa021da91a3cd3162a92f672c571b9` same tree as head. Integration job 163060358341: 16 OS terminal Worker records, 16 parent point samples; all 2 source, 4 payload, 8 mesh and 9 memory boundary cases PASS. Worker resident 29.96–30.22 MiB, job/process commit 8.86–9.11 MiB; parent private 36.09–67.81 MiB, working set 87.87–137.83 MiB, managed 3.95–7.82 MiB. Ranges are separate observations, not combined peaks or actual hardware evidence. DR12-N05 disposition remains pending.

## Verify-first: RND-SR01-N02 / DR10-N04

Existing independent probe checks a 1024 mm inexact coordinate and a collapsed triangle near 1 mm, but not paired exact synthetic geometry at origin and large offset. NeutralMeshAdapter directly converts world mm to float32 and rejects component error > 1e-5 mm or invalid rounded winding. No local-origin transformation. At 900000 mm float ULP is 1/16 mm, not a machining tolerance. Test only existing adapter routes (legacy flat provenance and V2 declaration), no cone audit impersonation, no new model support.

Exact binary width q = 2^-20 mm, unit height, z=offset. Source and hypothetical rounded vertices lie exactly on the analytic plane. Doubled source area (mm²) is width × 1 mm; rounded area separately calculated from rounded vertices. Width is a thinness proxy for this fixed height, not a quality policy. Expected classification specified independently before adapter call.

| Case | Offset mm | Width q | Rounded area2 q | Error q | Expected |
|---|---:|---:|---:|---:|---|
| origin-unit | 0 | 1048576 | 1048576 | 0 | ACCEPT |
| origin-thin | 0 | 8 | 8 | 0 | ACCEPT |
| far-unit | 900000 | 1048576 | 1048576 | 0 | ACCEPT |
| far-grid | 900000 | 65536 | 65536 | 0 | ACCEPT |
| far-thin | 900000 | 8 | 0 | 8 | STEP_ADAPTER_FLOAT_WINDING |
| far-overprecision | 900000 | 16 | 0 | 16 | STEP_ADAPTER_PRECISION |
| far-half-grid | 900000 | 32768 | 0 | 32768 | STEP_ADAPTER_PRECISION |
| mid-subgrid | 1024 | 32 | 0 | 32 | STEP_ADAPTER_PRECISION |
| far-degenerate | 900000 | 0 | 0 | 0 | MESH_DEGENERATE_TRIANGLE |

Four acceptance cases require exact preserved rounded buffers/indices/normals and unchanged source. The near-zero far-thin case has error 8q = 0.00000762939453125 mm within existing guard but rounded area zero; distinct from error 16q exceeding guard. Degenerate original triangle is rejected by MeshSnapshot before adapter. Nine exact records × two adapter routes; workflow verifies case/order, full analytical fields and classifications. No rendering of synthetic cases: only adapter buffers, so render=NOT_RUN; existing real T001/R2/R5 frame controls are unchanged. No graphics precision fix, area threshold, tolerance/angle default, or new STEP acceptance. A separate local-origin design requires proof and owner decision if later needed. Actual far-offset rendering, instrumentation overhead, larger workload/hardware baseline and independent finding dispositions pending. PR #185 draft; Foundation/main unchanged; product/performance HOLD; no merge.
