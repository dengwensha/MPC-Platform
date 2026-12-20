# MPC-UI-PV02-CL01 — Physical evidence archival

Date: 2026-12-20 (Europe/Istanbul). Owner approved archival after DR05 Addendum A1 / MPC-PV02 independent evidence review. Documentation/evidence only, not installation, redistribution or product approval.

## Fixed references

- Tested candidate: `0d8fb3b27832ec9c2617808759a8db6a2a472f8a` (PR #175).
- CI checkout: `722d4969fb4e01c7825a42b431b453f74c3ec10f`; foundation merge: `9308c3ae2e18df48a93b7b4a9a37c8bac2ee9291` (same content tree).
- [Renderer CI](https://github.com/dengwensha/MPC-Platform/actions/runs/50656256791), [full CI](https://github.com/dengwensha/MPC-Platform/actions/runs/50656256792): 8/8 jobs, 2298/2298 full regression, 47/47 mesh tests, zero warnings per reviewed logs. Post-merge [foundation CI](https://github.com/dengwensha/MPC-Platform/actions/runs/50665254904) and [full CI](https://github.com/dengwensha/MPC-Platform/actions/runs/50665254892) succeeded.
- [CI physical validation package](https://github.com/dengwensha/MPC-Platform/actions/runs/50656256791/artifacts/17378417366): 7,297,722 bytes; GitHub reported SHA-256 `a62d9c07a3f1079f4b625840304cd8c7bed945ee35200dd3de0b0784354e1427`, expiry 2026-12-27 17:26:22 UTC. This is a distinct ZIP; no published binaries are included in this PR. Independent reviewer could not download CI artifact. On 2026-12-20 the development agent separately downloaded the exact CI ZIP: size and digest matched GitHub, CRC clean, all 81 files matched their manifest hashes, the CI manifest and Owner evidence manifest were byte-identical. This resolves the previous artifact-access limit for the development agent, not an independent physical rerun. The package is archived separately for internal use.

## Original Owner evidence

`MPC-PV02-Evidence-20261220-214931.zip` (54,794 bytes) is preserved byte-for-byte (CRC clean), SHA-256 `87c6167db2997f939454ec3ad2d87242f42fdbf47c4c993d0c18db5d6d2f47f6`. Owner approved preserving its truncated local path. No independent workstation access or physical reproduction. Four raw logs are UTF-16LE / CRLF. Internal hashes:

| Entry | Bytes | SHA-256 |
|---|---:|---|
| dense-resource.log | 29558 | `500eb934f85603066e43efed8aa3011a432b2bbacf41ae36d10369cae767a1f9` |
| environment.log | 2596 | `72c41d13be0d6f147b39a6f2ae13f003c19aaa0420037bd33beecd7700e8200f` |
| manifest.json | 12628 | `26ff6b2652ea625f9ca2da7c3ea0051453f9327ffe48b90e40590f01162186fd` |
| resource.log | 102142 | `23ee25737f696dbbaa199521421adcf11a07564b0c2bee80eb9a576dac3fea50` |
| step.log | 4624 | `17416e8bab70e8d74634cf4a916ac5a1bc7e1ff8f22284229166016876e07cdf` |
| viewer-t001.png | 6309 | `df43bcabd01b56593198d8de90c5744f1f97f0988c07b9aa257d72137171ae26` |
| viewer-t002.png | 21668 | `d37c6189f4be008dfd5fd06f3c15b8fb5c8882918750e848e395ad8b926734c0` |
| viewer-t003.png | 10792 | `41c8dd19fbdbf865043d2c8bbd7471bbb8b77ab8648dabf20dd9cd7a886a1a3a` |
| viewer-t101.png | 6289 | `5ff602d02ae386ef672909b5413cf4dd51379ea9e3c1e6d20b48024a6286b14d` |
| viewer-t103.png | 7395 | `7c2ebf6b530650e38cd8908a94ea700491a7bbdb67351904b41e5944a24b90bf` |

Manifest lists 81 entries; environment log reports all 81 verified and DLL SHA-256 `C7802CB241E15C2537712C8430F95C1355FBCBF0062423EAA42F84EDBE158FAC`, matching manifest. Actual binaries are absent here, so this is procedural Owner evidence, not an independent DLL hash reproduction. Five 984x557 PNGs show 12 / 28 / 76 / 632 / 99224 triangles with recorded source fingerprints (T001/T101/T103/T003/T002). Three runs report Hardware, .NET 10.0.11, Intel HD Graphics 620 driver 31.0.101.2140, Windows 10 x64. STEP smoke 8 accepted / 4 rejected; 200 prism and 40 dense sphere cycles complete; 21 and 18 samples respectively; outstanding=0, disposed=1. The log PASS markers are present; explicit exit codes are absent from the ZIP logs (reported in Owner console). Manual 5/5 final checks, new SolidWorks prism accepted and cylinder rejected are Owner statements, not independently captured in this ZIP. Initial manual opening failure remains unexplained.

## Resource and disposition

| Metric | Prism d20 | d200 | Peak growth | Dense post-GC d10 | d40 | Peak growth |
|---|---:|---:|---:|---:|---:|---:|
| Managed bytes | 3042944 | 2965136 | 0 | 8240568 | 8232568 | 4400 |
| Private bytes | 80814080 | 88670208 | 34684928 | 116961280 | 104964096 | 8486912 |
| Working set bytes | 155381760 | 170602496 | 42291200 | 190197760 | 182566912 | 11530240 |
| Handles | 606 | 633 | 27 | 629 | 630 | 2 |

Dense p50 226 ms / p95 354 ms (post-warmup) / max 898 ms; sampled private maximum 198340608 bytes; first dense frame 828 ms. WARP-only prism growth limits (32 MiB private, +16 handles) were exceeded on this device, not a hardware gate failure. Step-and-plateau, no continuous growth established; no guarantee of absence of leaks, VRAM or long-session evidence.

Senior Review: PV02 CLOSED (Owner evidence); G5-P PASS for this candidate and single device only; A04 READY with DR05 conditions 1/2/4 retained; Product NOT READY. A1-N01 OPEN; A1-N02 PARTIAL; M12 prototype satisfied/product OPEN. PV02-N01 hardware thresholds (Medium), PV02-N02 evidence chain gaps (Low), PV02-N03 manual diagnostic (Low) remain open. DR5-N01/N02, M6–M11, DR2-N05, PV-N02…06 and product gates are not closed by this archival commit.

No source, tests, dependency, workflow or executable mutation. Foundation PR #156 remains draft; main unchanged; no automatic merge approval.
