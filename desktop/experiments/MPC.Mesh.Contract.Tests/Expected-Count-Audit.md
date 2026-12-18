# UI-MS1-A04 — Harness expected-count enforcement [HARDEN]

Start / reviewed prior head d290b809e14d12a3f28a11414db0a529976dfb8f, renderer CI 50288614819 and full CI 50288614815 PASS.
SR01 UI-F11/M5: source verification shows planar Program.cs already requires passed == 28 and SolidProbeCases.cs already requires passed == 14, contrary to the generalized finding. Both run each test before incrementing and throw on failure. The mesh harness compared passes to cases.Length, so deleting a case could silently turn green. No production logic is involved.

- Fix only mesh harness with an independent fixed expected count (23); reject a changed case count before executing, and require the same fixed passed total before success.
- Missing-case control deliberately removes one existing case in the same harness and must exit 1 with exact expected=23 actual=22 diagnostic and no PASS marker. Unknown arguments fail. CI surfaces the negative test as a separate explicit PASS only when expected failure is observed.
- CI independently requires one exact summary marker per suite (23, 28, 14) with successful process exits. Existing planar and solid harnesses already enforce counts; do not duplicate or rewrite them.
- No product, geometry, dependency, fixture, renderer algorithm, UI-F01 pin or guard changes; no merge. Exact-head renderer and full regression/corpus required. M5 pending evidence and independent review.
