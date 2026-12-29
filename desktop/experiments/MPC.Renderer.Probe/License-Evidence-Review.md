# UI-MS3-A03 — License evidence reconciliation (UI-F12/M7)

Status: evidence audit only; redistribution/product gate HOLD.

Baseline `592d56a78196a4d67488ceb7088230c10fd4d8ab`, renderer run 50302330891 / full validation 50302330875, both green. Artifact 17229990285 was downloaded and independently SHA-256 verified against its GitHub digest. The exact 22 restored package rows, content hashes, selected assets, notice path/byte/hash records and actual publish ownership are versioned in the reviewed register.

## Evidence findings (not legal approval)

| Evidence category | Restored packages | Published packages |
|---|---:|---:|
| Tagged package MIT license file | 5 | 5 |
| NuGet MIT expression | 9 | 8 |
| SharpDX tagged-source MIT text, no package notice | 6 | 6 |
| Legacy Microsoft URL, exact license unresolved | 2 | 0 |
| Total | 22 | 19 |

The 19 runtime packages own 45 published files, including 26 Roslyn localized resources. Three restore-only packages (Microsoft.CodeAnalysis.Analyzers, Microsoft.NETCore.Platforms, NETStandard.Library) have no observed published files. Six remaining files belong to the two MPC assemblies and their build/runtime metadata. The base publish, not the Roslyn-free temporary experiment, is the reviewed configuration.

- Helix 3.1.2 package license files contain MIT text and authorship; their notice hashes match.
- CommunityToolkit and Microsoft.Extensions packages contain MIT expressions plus license/third-party notice files; preserve original package notice bytes for any future distribution.
- Cyotek.Drawing.BitmapFont has an MIT expression but no captured license/copyright file. Roslyn Common/CSharp have MIT expressions and third-party notice RTF, not a captured standalone copyright/license file. Resolve exact-version copyright/notice material before distribution.
- SharpDX 4.2.0 package metadata points to the historical license URL and contains no captured notice file. The GitHub v4.2.0 tag resolves to commit `8e5df9f17b1d328c595a9df5851dbb2537b55621`; its License.txt is MIT text. Exact bytes: 1074, verified Git blob and SHA-256 in register. This corroborates source license, not exact binary-package provenance or completeness of notices.
- Old Microsoft.NETCore.Platforms and NETStandard.Library carry the same legacy URL and third-party notice hash; exact primary license terms remain unresolved. They are not observed in the published renderer, but remain in the restored graph. Do not infer MIT solely from the notice text.

## Gate

Match all 22 original package identities/versions, locked content hashes, license metadata, notice hashes and selected asset lists to the reviewed register. Match the actual publish dependency manifest's runtime and resource assets to package ownership and all 51 published files; unknown/missing assets or drift fail CI. Keep prior build, render and Roslyn-free comparison gates.

No package or product code changes, no legal opinion, no distribution approval, no third-party notices bundle yet. M7 evidence review is ready for independent verification only after this gate passes. Exact copyright/notice resolution, packaging and legal/product acceptance remain open. SharpDX maintenance risk (M8) is a separate owner decision.
