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
