# CP01-H02B02 — isolated Helix projection pan A/B [VERIFY → NEW BUILD]

2027-01-01. Start/reviewed H02B01 60a35b098c63b3adedf8d82888e7903b5b31a289. Renderer 53184336697 and Full 53184336705 successful; CI merge tree equals head; existing 532 isolated case gate unchanged. Draft PR #185; no merge or product activation.

## Bounded experiment

Actual Helix viewport, two synthetic 5000 mm span fixtures: two planar patches at shared depth, then two patches at depths 8750 and 11250 mm. Binary-exact translated source origin 10000+1/65536 mm; regional float buffer checked against independent exact coordinates. Both cameras use same eye, look, up, clipping and reference depth; square viewport, 90-degree perspective FOV and 20000 mm orthographic width match reference scale at depth 10000. Pure translation (500,1500,0) and its inverse, not user input events. No STEP admission, Viewer publication, Worker or product change.

Independent expected screen edges use w/(2*d) for perspective and w/20000 for ortho. Verify four edges per patch against observed blue-pixel bounds; raster coverage allowance 1 pixel plus half-pixel centre sampling plus bounded fixture arithmetic term 32*2^-24*max(w,h). This is not a machining tolerance. Matrix coefficients checked and logged; positive-forward depth reconciled with returned D3D matrix for known depths. Movement, inverse, hidden control; mixed-depth perspective must exhibit unequal pan while ortho and equal-depth perspective must not. 12 actual frame PNGs and one hidden PNG, 12 JSON observations, 4 comparisons. The capture uses central-half ROI to avoid statistics overlay; analytic projected edges are strictly inside it.

Limitations: synthetic fixtures only, isolated renderer, WARP CI is not target GPU, matrix/raster qualification is bounded to the exact fixture and not a general float32 or depth visibility proof. No default change, no acceptance of physical jump. Next after CI: reviewed STEP A/B and then H02C fit/depth lifecycle, preserving earlier gates. Product/merge/DR14-N02/pan acceptance HOLD. Actual C# and workflow execution pending CI.
