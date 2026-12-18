# MPC-UI-02-A01 renderer compatibility experiment

Start: `38c933218b7b323c3630afdc597e608dd3459017` (Desktop and Core CI PASS).
This non-product WPF executable is not referenced by the Desktop solution or
Core. It tests the exact stable candidate HelixToolkit.Wpf.SharpDX 3.1.2 under
the nested .NET 10 SDK. The package includes retired SharpDX dependencies;
this experiment does not authorize them for product use.

Sources:
- https://www.nuget.org/packages/HelixToolkit.Wpf.SharpDX/3.1.2
- https://github.com/helix-toolkit/helix-toolkit/tree/v3.1.2
- https://github.com/sharpdx/SharpDX

The CI gate restores from NuGet.org, audits all direct/transitive dependencies
with warnings treated as errors, preserves resolved package versions and
builds Release. The runtime check requires an actual render notification,
an attached/renderable reference cube, a Direct3D device, and reported triangle
count of at least 12. It logs driver type and feature level. A 30-second
observation timeout is a smoke limit, not a performance requirement.
The renderer's internal frame/triangle reports are not a pixel/image comparison
or physical GPU acceptance. A runner without a suitable device is a potential
environment limitation and must not count as a render PASS.

For local physical verification later, from this directory:
```powershell
dotnet run -c Release
```

The reference cube is synthetic, not STEP or canonical geometry. No Core,
Worker, product UI, or user machine changes. Do not merge this experiment.
Review the resolved package inventory, licenses, lifecycle and physical GPU
evidence before any future product adoption. The committed lock file is for the isolated experiment only; package policy must be approved before production.

## A02 — Dependency lock and license inventory (experiment only)

A01 head `7a8dfbd3aa5d305c078863363ae0f64ea862778b`, CI run 50246321278,
artifact 17203169832: WARP, feature level 11.0, 5 frames, 12 source/reported
triangles, observation 1352 ms. Release and all-package NuGet audit PASS.
The original artifact lock SHA-256 is
`0b9e354bfafdaef5336363032768a1a5dcb01d761730d927f0c574d38ce09042`.
The 22 resolved packages (one direct, 21 transitive) are now pinned to that
successful graph (Git LF normalization only) for repeatability, not for application distribution.

CI performs locked restore, repeats the all-package security audit, verifies
that restore did not change the committed lock, and inventories license
metadata directly from each restored nuspec into `licenses.json`. Missing
or legacy license information requires review; a metadata inventory is
not a legal opinion or distribution approval. The A01 build and frame
gate are unchanged. Physical hardware, image/pixel verification, license
review and product adoption are still open.

## A03 — Back-buffer image smoke and hidden-cube control

A02 exact head `40d968a91678ab610667ad382c27852015dcd2c7` passed CI
50247514680, with 22/22 license rows captured (9 MIT expressions, 5 license
files, 8 legacy URL-only metadata entries). Distribution review remains open.
The locked graph and application code outside the probe are unchanged.

The automatic test now captures the actual Helix DirectX back buffer into
`cube.png` after the existing frame gate. It hides only the blue cube, waits
for a subsequent frame, then captures `empty.png` with identical camera,
lighting and background. A bounded BGRA32 pixel smoke requires the blue cube
to occupy at least 1% of image pixels, including central pixels numbering at
least 0.5% of the image. The hidden-cube image must have no more than 0.1%
blue pixels and over tenfold reduction relative to the positive image.
Both PNGs and measured counts are emitted as CI evidence.

This is a color-presence and disappearance test, not a golden pixel equality
test, full geometry verification, or proof of physical hardware acceleration.
The 30-second timeout bounds both frame and image verification. Manual
interactive mode remains unchanged; only automatic CI hides the cube.
