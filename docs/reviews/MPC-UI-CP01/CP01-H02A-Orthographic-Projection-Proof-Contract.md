# MPC-UI-CP01-H02A — orthographic projection proof contract [VERIFY]

2027-01-01 (Europe/Istanbul). Start/reviewed H01 a2618687b6da2400c8dd3529c64491c2bbf622b4; exact-head Renderer 53146543860 and Full 53146543864 PASS; tested merge 4603b05c88aeb0a77944957489d24fd62091005d tree equals head. PR #185 remains draft; Foundation #156 9d127552c395fca3b2ca486a86815eace2c0d06b and main unchanged. Product, merge, DR14-N02 final disposition and pan visual acceptance remain HOLD.

## Evidence and scope

H01 hardware evidence 20270101-165125 (RAR SHA256 7531cdc83c99ed57b7f1dcebb38fed49c3a477045188133d6ae273a049e0d8cc): 5000 mm synthetic plane 1594 samples / 2 pan gestures, reviewed oblique cylinder 6715 / 3, reviewed 45-degree oblique cone 2291 / 1. All six completed, zero dropped, identical look/up throughout the recorded gestures. Perspective shape change is a mathematically plausible contributor; WPF composition intervals are not GPU-present timestamps. No root-cause or visual acceptance claim for the perceived jump. H01 source/profile/content/binding and admission controls remain in force.

Owner direction: orthographic preferred default for V1 engineering work, perspective optional, true isometric initial orientation and six standard views, subject to qualification; display-only, not a geometric or CAM policy. 5000 mm V1 qualification envelope (not new source/runtime limit), existing minimum-radius and angle policy unchanged.

Current exact-head constraints: Viewer Program constructs a PerspectiveCamera (FOV 45, direction (4,3,5), not true iso); ViewerWindow.ShowMesh explicitly rejects non-perspective cameras in opt-in regional admission; FitCamera does nothing for non-perspective cameras; CameraDepthBinding holds a fixed PerspectiveCamera; integration trace/zoom test assumes FOV and look-vector length. Existing Helix 3.1.2 package remains pinned. RegionalCameraFrame is projection-independent. CameraDepthRangeCandidate computes positive forward depth against eight AABB corners and is not by itself an orthographic clip proof. Existing S04E exact dyadic clip oracle and perspective/depth negatives must not be replaced or relaxed.

H02A is contract-only: no runtime implementation, tests, CI policy, package change, geometry, Worker, tolerance, admission or product default mutation. Future H02B is justified as a limited opt-in A/B diagnostic, not production migration.

## Independent reference and mathematical invariants

Use an orthonormal camera basis R,U,D (right, up, forward), camera eye E and world point P, with x=dot(P-E,R), y=dot(P-E,U), d=dot(P-E,D). Test reference must be independent of Helix, production camera helpers, canonical mapper and mesh producer. Use exact rationals for known fixtures, existing independent dyadic oracle for representable binary32 clip matrices; do not treat rational source equality as proof of Float32/GPU visibility.

For a viewport of width w, height h (DIP or pixels, consistently), aspect a=w/h, horizontal orthographic width W>0, horizontal and vertical screen scale s=w/W, visible height W/a. Screen reference S_o=(w/2+s*x,h/2-s*y); depth is independent of x,y. Standard positive-forward D3D [0,1] reference z=(d-n)/(f-n), 0<n<f; actual backend matrix/handedness/clip conventions must be observed and reconciled before comparison, not assumed. Perspective reference S_p=(w/2+F*x/d,h/2-F*y/d) for positive depth, horizontal focal length F=w/(2*tan(horizontal FOV/2)). Match apparent scale at reference depth d0 by F/d0=s. If backend defines FOV differently, compare actual matrix using the correct conversion.

For pure pan T=alpha R+beta U, E'=E+T and target'=target+T, R,U,D,d,W all unchanged. Ortho delta=(-s*alpha,+s*beta) for every visible point, independent of depth; edge vectors, apparent shape and depth order invariant. Perspective delta=(-F*alpha/d,+F*beta/d), different for differing d; not a failure of perspective math. Translation reversal and splitting into increments must agree exactly in the rational reference, then within separately derived binary32 error bounds for backend. Shared world/render origin change O: replace both P and E by P-O and E-O, keep directions; same projection. No source mutation.

Fit (next stage): with centered projected bounds half-extents hx,hy and aspect a, require W>=2*max(hx,a*hy) before explicit viewport margin, simultaneously verify all corner depths are strictly inside certified planes. Valid width neither proves depth nor guarantees subpixel visibility. Zoom in ortho changes W; not require eye distance to change. Orbit changes basis; do not apply pan invariants across orbit or zoom. For a right-handed Z-up true iso view use eye direction proportional to (1,1,1), look towards target; standard views independently specify look/up to avoid collinearity. Reprojection/picking mapping not in H02B acceptance.

## Exact positive and negative fixtures

Reference-only known answer: w=800,h=400,W=20,E=(0,0,10), R=(1,0,0), U=(0,1,0), D=(0,0,-1), T=(1,2,0), P=(-2,-1,0), Q=(2,1,-10). F=400 gives matched perspective scale at d0=10 (synthetic FOV, not production policy).

| Reference witness | Exact expected result |
|---|---|
| Ortho pan P and Q | both (-40,+80) screen units; delta depth 0 |
| Perspective pan P / Q | (-40,+80) / (-20,+40) |
| Ortho projected Q-P | (160,-80) before and after pan |
| Reverse T | original projected P (320,240), d=10 |
| Rational oblique R=(3/5,4/5,0), U=(0,0,1), D=(-4/5,3/5,0), T=R+2U | (-40,+80) |
| Common offset O=(10000,-10000,10000) applied to P and E | unchanged (320,240), d=10 |
| Fit hx=3,hy=4, wide a=2 and tall a=1/2 | minimum W=16 and W=6 respectively |
| n=1,f=21,d=10/20 | depth 9/20 and 19/20; no change under pan |

Independent Python fractions preflight executed at H02A: 12/12 exact assertions (near/far both projections, pair vector, inverse, oblique, common origin, two aspect fits, depth values and no depth change). Reference arithmetic only; no C#, real viewport, GPU or product acceptance asserted.

H02B mandatory negative controls: deliberately rotate basis during pan; alter W during pan; use perspective unequal-depth model against orthographic invariant; offset mesh but not eye; wrong vertical sign; incorrect aspect; nonfinite values or W<=0 or h<=0 or invalid depth range/zero or collinear basis. For fit, clip a corner by insufficient width or bad near/far. For depth choose distinct close surfaces, verify actual format/rounding and report unresolved visibility; preserve S04E standard/reversed depth counterexamples. Negative controls must fail their intended independent check, not pass by merely comparing the implementation against itself. The perspective counterexample is expected to fail ortho pan invariance but must pass its own reference. Use representable simple exact cases for bit equality where applicable; for nonexact actual backend derive conservative component/screen error bounds from observed binary32 matrix/coordinate arithmetic, viewport and projection, separate presentation error from geometry tolerance and report undecidable cases. No invented fixed pixel epsilon or relaxed geometry budget.

## H02B and later gates

1. H02B: test-only independent reference positive/negative cases then actual same-geometry Helix A/B in isolated probe on exact reviewed fixtures (synthetic 5000 mm plane plus mixed-depth or tilted geometry; subsequently accepted STEP cylinder/cone). Match orientation, target-depth scale, viewport, origin, mesh content and camera moves; assert fixed ortho width and consistent corner/pixel translation at visible, unclipped landmarks; perspective matches its own prediction. Use independent raw samples and actual renderer observation; do not claim physical from WARP. Baseline existing perspective path intact. No default switch.
2. H02C: bounded fit and depth lifecycle for both projections, invalid views fail explicitly, no silent stale fit or unsupported-camera bypass; portrait/wide, zoom both semantics, clipping and detach/reload/clear/close. Preserve original perspective behavior before considering activation.
3. H02D: only if B/C pass, opt-in real Viewer + regional publication evidence for both projections; same source/provenance/geometry identity, one expected read/Worker/audit/admission/publication, no repeated work on pan/zoom/orbit, rejection/cleanup remain. Camera replacement must detach old binding before rebind and never use stale bounds. No canonical change.
4. H02E: hardware A/B on same system and screen recording, horizontal/vertical/fast pan plus orbit/zoom separately. Collect native input/camera timing and actual rendered-frame observations separately; WPF composition alone is not present timing. Compare visually obvious jumps and shape changes at matched scale; report input/event gaps and measure probe perturbation if relevant. Preserve six-view geometry and performance evidence; no unsupported frame-rate or latency budget. Owner visual acceptance required.
5. H02F: only after independent evidence and owner approval of activation, adopt orthographic default and perspective optional; use same projection-independent geometry, retain existing camera/legacy tests, exact-head CI and Senior Review before merge. General performance PB01, DR14-N02 and prior review findings tracked separately; no product closure implied.

Completion of H02A means reference contract recorded and verified, not an implementation or H02B success. Reviewer may challenge math, coordinate convention, test scope and negative controls before any product change.
