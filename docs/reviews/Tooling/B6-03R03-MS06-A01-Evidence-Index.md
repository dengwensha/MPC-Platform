# B6-03R03 MS06-A01 — Evidence index and T3 disposition
2026-12-17. Docs only. Owner GitHub-only authorization; main 3dc27076e226f02edf8e44ffab9de879bd965d2e unchanged. Start docs aededa9cacba80f560e795224dc9b5bc836fc7ac.
## Exact evidence
| Slice | Head / run | Evidence and disposition |
|---|---|---|
| MS01 | docs PR152; OD03 at 1ec8f1a | O1–O6 approved; original SR02 B6 MD archived; full first rev8 still missing; G1 partial |
| MS02 | PR153 32b9eacaeff3f626b6e4867a72f436d310f851b5 / 50004145095 | CI success; bounded graph/issuer tests; independent review pending |
| P1 | b46a75dfe6e5892900fdbea4846ea275ad06b426 / 50006180311 | P1 result in docs; six synthetic normal exits; resident post-exit observed; scoped PASS |
| P2 | 58aa120b12ea43ffab1e2f7e83637de835dfd477 / 50008032393 | P2 synthetic result; six observations; 384 default, 320 explicit; real R03 pending |
| P3 | 136c3e9d910da6940fe5167eaea45a6362be37a6 / 50011523545 | P3 result includes original FAIL b098841 and FIX01; six scoped PASS; pre-assignment crash not proven |
| MS05A | PR154 1d69d26fb98b4d588de2b7f15de99e457446ed69 / 50015312906 | CI success; artifact 17098256088; managed exit 20/21, UX-ERR-01; independent review and raw artifact inspection pending |
| MS05B | PR155 cbb4cbb392e52ba870c4186875c0efd32e5858ba / 50017414552 | CI success; exact PR merge checkout c80d8fecd9d8eff38818465afcc3d65d525384db; scope incomplete; DO NOT MERGE |
## T3 artifact verification
Artifact 17099308793, 1164731 bytes; downloaded ZIP independently hashed: 78356be4371b7073b05a05cb86d6356e802f563bd58ed23f4dfc8524d7c11ca3, matches provider. Raw A-public-Windows/Assessment.json, capture/Summary.json, twelve Comparison/Repeat JSON files read. Two trials; nine corpus + thirteen controls + five negatives, exact projected equality and repeat equality (all twelve reports true; assembly provenance fields and existing inner cause text exclusion). 54 fresh probe processes, 216 measured calls, 108 untimed warmups; all semantics/input identities and released object collection verified by summary. R03 remains Blocked with 187 reasons, not readiness.
| R03 | Baseline peak bytes | Current peak bytes | Reduction | Warm allocation increase | Incremental startup proxy bytes |
|---|---:|---:|---:|---:|---:|
| Trial 1 | 532885504 | 399450112 | 25.0402% | 37.4197% | 50592 |
| Trial 2 | 531517440 | 399425536 | 24.8518% | 37.4197% | 57480 |
R03 ~380.95/380.92 MiB current probe peaks. Both >=15% reduction, time/retained pass; warm median delta -205.52ms within 260.84ms intertrial noise, no speedup claim. First invocation 3.465/3.785s, NOT cold Worker. Allocation gate false: R02, R03, T103 (3/9); R03 above prior D01 tradeoff reference ~35.36%, seek explicit review of new measured tradeoff, not silently accepted. Absolute startup proxy false per unchanged evaluator; incremental across nine 37208–57480 bytes <=1MiB consistent with D02, not new cold startup acceptance. No mutation of gate evaluator or limits. Historical A Windows peak reduction ~28.27/28.41% vs current ~25.04/24.85%; different runner/time, not direct same-run A-to-T3 comparison. Retain T3 source correction for review, do not claim optimization fully accepted. ScopeIncomplete: private20 missing, actual Worker budget not accepted, ProductAccepted false, Windows20Inferred false. No product merge. Source delta relative to A only two files; #147 unchanged, #155 draft experiment. Independent review must assess T3 and fresh paired A-vs-T3 if required.
## Next
A02 ADR amendments, A03 VM updates, A04 risk/gate reconciliation, A05 cross-PR independent review packet. No new limit or product enforcement. G4/G5 HOLD; G6/M2/production NO-GO.
