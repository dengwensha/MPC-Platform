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

## A04 — Renderer adoption gate (VERIFY / evidence hardening)

Reviewed start: `10665376bf3d094d772964adcc0cbad874021f65`.
A03 exact-head CI 50250789922, artifact 17205368013: Release and locked
all-package audit PASS, WARP / Level_11_0, 5 frames, 12 source/reported
triangles, 884 x 561 images, 63,228 positive blue pixels versus 411 hidden
(central 61,285 versus 0). This is feasibility evidence, not GPU or product
acceptance. The PR diff remains confined to this probe and its workflow.

### Package and lifecycle gate

The fixed graph contains 22 packages. Nine explicitly declare MIT, five carry
an embedded license file (HelixToolkit family), six SharpDX 4.2.0 packages and
two Microsoft legacy packages (NETStandard.Library 1.6.1 and
Microsoft.NETCore.Platforms 1.1.0) declare only a license URL.
SharpDX upstream is MIT and development/maintenance ended in March 2019:
- https://github.com/sharpdx/SharpDX/blob/master/LICENSE
- https://github.com/sharpdx/SharpDX/blob/master/README.md
- https://www.nuget.org/packages/HelixToolkit.Wpf.SharpDX/3.1.2
- https://www.nuget.org/packages/NETStandard.Library/1.6.1
- https://www.nuget.org/packages/Microsoft.NETCore.Platforms/1.1.0
- https://github.com/dotnet/core/blob/main/license-information.md
- https://github.com/dotnet/core/issues/9658 (reported historical license URL ambiguity; not authoritative license terms)

Source repository terms alone do not establish all package-version or binary
redistribution terms. In particular, do not silently relabel the two legacy
Microsoft packages as MIT. New inventory fields record discovered package
license/notice files (relative path, SHA-256, byte count, text up to 256 KiB)
and selected compile/runtime/native/build asset groups from project.assets.json.
Missing evidence and file sizes over the limit require follow-up. Selected
assets are not a final publish manifest. Before product distribution, reconcile
all 22 exact package versions with actual publish assets, exact terms and
required notices; obtain explicit acceptance of maintenance and distribution
risks. NuGet audit success is not a promise of future security maintenance.

### Conditional design recommendation (not product authorization)

Retain Helix as a replaceable experiment candidate. A future renderer-neutral
mesh and viewport contract must not expose Helix, SharpDX, WPF, DirectX or
GPU-specific objects; Core owns canonical B-Rep, not render state. Only the
adapter may depend on graphics libraries. Product adoption remains HOLD until
license/package review, lifecycle risk acceptance and physical GPU verification
pass. No product package references, lock changes, Core changes or merging of
this experiment are authorized by this record.

### Deferred physical GPU verification protocol

Run on the reviewed commit with the exact nested SDK and Windows desktop
runtime, on a real interactive Windows graphics session (not headless CI):
```powershell
dotnet --version
dotnet restore MPC.Renderer.Probe.csproj --source https://api.nuget.org/v3/index.json --locked-mode -p:NuGetAudit=true -p:NuGetAuditMode=all -p:TreatWarningsAsErrors=true
dotnet build MPC.Renderer.Probe.csproj -c Release --no-restore --warnaserror
$env:MPC_RENDER_EVIDENCE_DIR = Join-Path $env:TEMP ("mpc-render-evidence-" + [guid]::NewGuid())
New-Item -ItemType Directory $env:MPC_RENDER_EVIDENCE_DIR | Out-Null
dotnet run --project MPC.Renderer.Probe.csproj -c Release --no-build -- --ci |
    Tee-Object -FilePath (Join-Path $env:MPC_RENDER_EVIDENCE_DIR "render.log")
$LASTEXITCODE
```
Stop after any failing command. Capture reviewed commit, SDK, OS, GPU model,
driver version, adapter identity and driver type, feature level, both PNGs and
render log. Require exit 0, both render/pixel gates, graphics adapter evidence
consistent with actual hardware (not WARP/software), and feature level 11.0
or higher. If hardware identity cannot be tied to the active renderer, HOLD.
Separately run interactive mode and observe cube rotation, zoom, window resizing,
and clean closure; repeat open/close three times and record errors or visible
artefacts. This is a smoke protocol, not a capacity or performance baseline.
Do not execute on the owner's machine until the owner schedules that test.

A04 CI verifies the enhanced evidence collector and repeats the unchanged
probe gates. Physical acceptance, exact distribution review and final product
decision remain explicitly pending even if CI is green.

## A05-S02 — Neutral mesh to Helix adapter (experiment only)

Start/reviewed: 4ff132846db1fae3b2e90ff8428ad50194dd5f29.
A05-S01 CI 50258238699 passed 23/23 headless contract tests, dependency
isolation and unchanged Windows renderer smoke. BUILD JUSTIFIED: the former
renderer uses its own AddBox; it must instead consume our immutable snapshot.

The renderer now references MPC.Mesh.Contract, and compiles the exact same
synthetic reference fixture as the headless harness. The adapter accepts only
unitless synthetic positions with omitted normals and exactly representable
single-precision coordinates. It keeps source triangle order and outward
winding, expands 8 indexed source vertices to 36 render vertices (flat
triangle normals), and rejects invalid float normal calculations. Source face
associations stay with the snapshot; hit selection is not implemented.
No general CAD coordinate conversion, automatic healing or precision policy
for physical parts is implied.

Before creating the actual scene mesh the automatic probe verifies all 36
renderer coordinates, indices, flat normals and association order against
the fixed cube fixture, plus three rejections (dimensional units, supplied
normals, inexact float conversion). It emits MPC_MESH_ADAPTER_PASS with the
actual counts and revision. Frame count, actual triangle count (exactly 12),
blue back-buffer and hidden-cube controls remain mandatory. The old AddBox
path is removed; no fallback renderer-generated geometry.

Only the internal project node is added to the lock; all 22 external package
versions, dependency records and content hashes are unchanged. The inventory
separately checks the exact internal project and the entire external graph;
the 22 package license rows are still required. The separate Linux mesh
contract test/harness remains free of graphics dependencies.

The experiment remains a draft and is not a product integration. Physical GPU,
exact distribution review and lifecycle risk acceptance remain HOLD. No Core,
Worker or product Desktop code changed. No real STEP part support.
