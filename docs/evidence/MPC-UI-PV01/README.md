# MPC-UI-PV01-A06 — Physical evidence reconciliation

Date: 2026-12-20 (Europe/Istanbul). Evidence for the exact **tested and senior-reviewed** candidate `7ae8a75547c722704ca4d4b31d72db50cc676d82`, not for a later executable. PR #174 against #156 foundation (`1bb4b29c073e00451c072829ab0391fd9f7a46bc`); CI checkout `9b49c5bb40db783cd99ef0cff0c690f3a9022529`, identical tree to tested candidate. This is a documentation/evidence-only reconciliation of DR04 PV-N01 and the available part of PV-N05.

## Evidence classification

- [Renderer CI](https://github.com/dengwensha/MPC-Platform/actions/runs/50598062909) and [full validation](https://github.com/dengwensha/MPC-Platform/actions/runs/50598062935): 8/8 jobs, 2298/2298 regression, zero build warnings/errors on the tested SHA. The CI evidence is not retagged as a hardware run.
- [Physical validation artifact 17353968954](https://github.com/dengwensha/MPC-Platform/actions/runs/50598062909/artifacts/17353968954): 7,246,313 bytes, SHA-256 `9aca842bfce77b06c00753beb1d5942eb2b4ecae82e6be262407b526b3655b6c`. On 2026-12-20 the development agent downloaded the exact ZIP, checked the ZIP digest, enumerated 78 entries (77 manifest records plus manifest itself), and checked all 77 entry SHA-256 hashes against the archived manifest. No packaged executable was run in the development environment. Actual ZIP expires 2026-12-27; no third-party binaries are committed here. Manifest is unsigned; trusted CI artifact digest is the provenance anchor.
- Physical resource log: exact bytes of the owner's pasted console text, not a claim to possess the original on-disk Tee log. SHA-256 `58d784d07d51702b36c364a29f635fd00818e865cdb981a96497fdb53309dc94` matches DR04. All ordered 200 loads, 200 clears, 200 rejection markers, 21 samples, source hash, outstanding=0, disposed=1 and exit 0 were programmatically checked. No direct workstation access.
- STEP and environment: owner-pasted console excerpt reproduced in step-owner-excerpt.txt. No original standalone step.log or separate GPU environment file received. Owner reports package integrity PASS. Installed WindowsDesktop and NETCore runtime 10.0.11; GPU inventory Intel HD Graphics 620 driver 31.0.101.2140. Resource console reports Hardware, runtime 10.0.11, process64=True, logical_processors=4. CI used 10.0.16; patch parity is not established (PV-N04).
- Screenshots: original owner-provided WebP files (T001 rendered and supported rejection message). No claim to independently reproduce workstation frames. Initial pan/orbit issue followed by owner-confirmed manual 7/7 PASS after default-gesture instructions. Root cause is not independently proven; discoverability remains PV-N02.

## Reproducible resource observations

| Metric | Cycle 20 | Cycle 200 | Peak growth after cycle 20 |
|---|---:|---:|---:|
| Managed bytes | 3050040 | 2982216 | 1032 |
| Private bytes | 83558400 | 82989056 | 6524928 |
| Working set bytes | 158842880 | 164876288 | 12951552 |
| Handles | 628 | 631 | 3 |

All 21 samples are in the raw transcript. No product GPU budget, VRAM measurement, general tessellation, long-session guarantee or proof of absence of leaks. Physical results remain owner evidence, independently inspectable by a reviewer; final disposition of the conditional physical-validation gate belongs to Senior Review. G4/G5/product G6 and M6–M12 product scope stay open as previously recorded.

Prototype gesture reference: orbit = right mouse drag; pan = Shift + right mouse drag; zoom = mouse wheel. CAD-specific remapping remains a follow-up, not part of this evidence change.

## Record hashes

SHA-256 of individual archived records:
| File | Bytes | SHA-256 |
|---|---:|---|
| `ci-package-manifest.json` | 12034 | `80bd52f969273ff1595cbc8a03ab7eed2e33e9898ea2ce64fc84a8d2c6c36ff8` |
| `rejection-owner-screenshot.webp` | 7444 | `208d951518a74bb8efef15e3c925c1ca20fc638b622680e469f54c3384172039` |
| `resource-owner-console.txt` | 51121 | `58d784d07d51702b36c364a29f635fd00818e865cdb981a96497fdb53309dc94` |
| `step-owner-excerpt.txt` | 773 | `960c971e2c16048500d0e3a3a9c2fed78aec5d184e5cbe19409a121ec16036e1` |
| `t001-owner-screenshot.webp` | 8010 | `8e5b830b1de0ef8507de31e926c4bf70f4ee993afd0858b113c18b42786f210e` |

No installer, production release, external binary redistribution or merge approval. Foundation #156 stays draft; main is not touched. PV-N03/04/06 and product or distribution scope of PV-N05 remain follow-up.
