# UI-MS1-A01 — Source fingerprint & cross-platform evidence audit [VERIFY]

Start: e0ed4d0fc3dec1c6f3ad85f3d0917968a28f781f (CI 50281323838 PASS).
Review: MPC-UI-SR01 UI-F01 (M1); follow-up M2 and M5 remain open.
One objective: reproduce the reported checkout-dependent T001 identity using exact Git object bytes on both operating systems and test geometry equivalence for LF/CRLF.

- Independent evidence: Git object identity, raw SHA-256, derived LF/CRLF SHA-256, worktree bytes, renderer pin, Git attributes/config, tracked STEP paths and textual references. Binary extraction uses Git cat-file via Python subprocess, never PowerShell text redirection or file re-encoding.
- Existing guarded test-only pipeline compares topology, source face identities, coordinates, normals, triangles and associations for both byte variants. Source SHA-256 must differ. No normalization of the admitted hash.
- Expected proof: historical pin matches CRLF, not LF blob; both OS audit jobs pass and their raw blob SHA-256 matches; both equivalence tests actually execute once and pass. Existing four regression/render jobs must also pass.
- This is a diagnostic gate: confirmation of the defect is not correction of the defect. If hypothesis or equivalence fails, stop and investigate; do not update pins.
- No change to fixture bytes, .gitattributes, production guard/source, package lock, PR #158, or production APIs. Global STEP attribute policy is deferred until the inventory is reviewed; prefer a narrow policy first if warranted.
- M1 remains open until canonical checkout identity is enforced on both OS and same-run rendering succeeds against the new reviewed blob hash. M2 test lineage and M5 harness count are subsequent bounded actions. Product gates remain HOLD. Do not merge.

## A01 verified — 2026-12-18

Reviewed head ff1b651de8e75e33a5d8815ebdb4dc46bd7c936a; CI 50286956700, six jobs PASS. Full Application 550/550; LF/CRLF equality 1/1 on each OS. Both audit ZIP digests independently verified:
- Windows 17222781923: cae73231afaf9e3efb90ee9e7b631c80bd9da8fcfee7c42f31d041e19e9983f4.
- Ubuntu 17222077630: 10d55967f2f683113e82bcb1f62cddc445db4a2fe775125d5524c30f984549fd.
- Raw Git object 5eed707292c78111daed517613eec98eb7bcfff0 (13242 bytes): 31F929F53E53A321399BDF0E6691A0DA34B8DF12F55BC73AB6EFBA458555751B.
- Windows autocrlf=true previously yielded A7270A9C6A1ACFB9769BF6AFCF6C1EA527E0FA80610C11931F68884498E76716; Ubuntu checkout was raw LF. Geometric buffers and source associations are equal, byte fingerprints distinct.

## A02 — Deterministic STEP fingerprint hardening [HARDEN]

Start: ff1b651de8e75e33a5d8815ebdb4dc46bd7c936a.
Scope: T001 only. Audit inventory has 20 tracked STEP files including BOM, invalid UTF-8 and structural controls, and prior B6 evidence references. A repository-wide *.step/*.stp change is not justified by the single reproduced defect. Other 19 fixture attribute policies and all bytes remain untouched; global disposition deferred to an independent corpus policy review.

- Exact path -text, preserving reviewed Git object bytes under any core.autocrlf setting; no renormalization/rewrite.
- Renderer source pin now exact raw blob SHA-256, never a normalized hash or accepted alternative. New negative control rehashes JSON carrying the old CRLF source fingerprint and requires metadata rejection (5/5 total).
- Matrix gate enforces raw Git object = checkout = pin, validates target attributes, unchanged text/EOL policy of other STEP fixtures and retained LF/CRLF guarded geometry equivalence. Renderer waits for both matrix jobs plus same-run STEP mesh.
- Extend existing full validation pull_request base filter to the isolated foundation branch to run Core/Application/Worker/Host Release regression and private real corpus checks. Main triggers and test logic remain unchanged.
- Acceptance: six renderer workflow jobs plus full validation PASS on exact candidate; both hashes match raw; 5/5 renderer negative controls; same-run mesh and PNG; no product code, lock, fixture bytes or guard pin changes. Independent delta review still required for M1 closure; global corpus policy, M2/M5 and product gates remain open. Do not merge.
