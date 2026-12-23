# MPC-UI-PV03-A03 — Camera interaction hardening [VERIFY → HARDEN]

Date: 2026-12-23 (Europe/Istanbul)
Start: 92dff0a77f056e16a90d2a4bc204812f3a6fe922, PR #181 draft.

Owner physical candidate: 92dff0a, exact CI artifact 17670427984, checkout 343d60e37d89189e4b9714371080a59eaefd8fa2 identical tree. Owner RAR SHA256 a993703cf837d6604ad55301ff63cdbb9a309840bf41e92ca9968bb68cb2993e: 17 files read, manifest byte-identical to artifact, five source negatives exact source plus LF, five auto/manual pairs had matching source/profile/content/binding, ten exit zero, 39 producer cleanups, Hardware driver Intel HD Graphics 620 31.0.101.2140, Windows 10 19045/.NET 10.0.11. Owner reports zoom and orbit fine, pan translates with minor rotation. PV03 conditional pass only, pan finding open.

Verify: ViewerWindow uses supplied Viewport3DX; no explicit inertia/InfiniteSpin or custom input routing in normal or opt-in paths. Helix documentation describes IsInertiaEnabled and InfiniteSpin (https://helix-toolkit.github.io/helix-toolkit/api/HelixToolkit.Wpf.SharpDX.Viewport3DX.html). Residual camera motion is a plausible cause, not reproduced on Owner device yet; simultaneous routing remains possible. Minimal candidate disables inertia and infinite spin in shared ViewerWindow, retains native gestures and all geometry/transport paths. Deliberate UX choice: no post-release kinetic orbit/pan/zoom. No user angular tolerance introduced.

Acceptance CI: actual loaded viewport camera force test after orbit, pan translation with unchanged look/up vectors relative error <=1e-6 across six samples; zoom remains functional. This checks command behavior not native mouse routing. Owner-only diagnostic records shift-right drag translation, look/up deltas and stability without intercepting native input. Physical follow-up: repeat orbit then pan with Shift held before right drag, wait after release; confirm translation without orientation change and zoom. CI WARP is not physical evidence. If still rotates, inspect routing/capture before further changes.

PV03-N02 culture-sensitive script path guard remains separate; old package was safely executed with process-local invariant culture. No alteration to old evidence, no new family, no product closure, no main/foundation merge.
