# MPC-UI-02-A02-S08 — Verified T103 Viewer integration
2026-12-20 | NEW BUILD | BUILD JUSTIFIED | Prototype only

Start d0fa5a2ad589b9873961e22f009e1796a4235921; tested merge 96d234c176c0119ff0ded743cd77b446b94659a0 has zero file differences. Runs 50634274663 and 50634274575: 8/8 jobs, 33/33 mesh tests, 2298/2298 full regression, Release 0 warnings. T103 face #407 and complete orthogonal solid both passed. Existing WARP Viewer T001/T101 frames verified. T103 source audit: raw Git blob d8e6b315187b51c97937f6b3db04e835bd3f4b8a, SHA256 B54769A3969B6FFD9EF582F1C0791C682561300CF79C15F4883095CD2A065CD4; Windows converted to CRLF in S07 (distinct digest).

## Scope
Pin exact T103 raw bytes using narrow -text attribute and Linux/Windows audit. Only exact verified T101/T103 take the audited orthogonal route in existing Viewer capture; T001 and other inputs retain legacy bounded behavior. T103 LF/CRLF/header controls verify geometry-identical headless meshes but only LF original can enter Viewer. No renderer, topology, Core/Worker or geometry algorithm change. No broad arbitrary STEP admission. Untrusted input worker isolation remains open.

## Acceptance
34/34 isolated mesh cases; unchanged full regression. New optional extended CLI smoke uses ordinary Open STEP path: T001, T003 rejection, T001 reload, T101, T003 rejection, T103, T003 rejection, T001 recovery. Exact source hash and actual triangle counts 12/28/76; 5 loaded and 3 rejected, empty scene after each rejection, disposal; 3 image artifacts with nonempty model sanity checks (not pixel-level island correctness). Legacy 5-argument smoke retained. Package adds T103 and manifest hash; physical GPU/manual evidence deferred. No claim of physical pass or independent Senior review. CI pending. #175 draft only, #156/main unchanged, no merge.

Next: curved surface tessellation discovery/spike after this checkpoint; preserve canonical authority and hybrid adapter boundary.
