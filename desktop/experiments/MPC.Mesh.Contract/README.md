# MPC-UI-02-A05-S01 — Independent mesh contract probe

Date: 2026-12-18 Europe/Istanbul. [NEW BUILD], experiment only.
Start/reviewed: f98cbd4d7e87900740ff3e475c82cd27fc849be7, V01 CI 50257125008 PASS.
See ../MPC.Renderer.Probe/Renderer-Neutral-Mesh-Contract-Discovery.md.

BUILD JUSTIFIED: existing renderer directly creates a Helix mesh; the reviewed
Desktop shell and import summary do not expose an independent indexed render
snapshot. The experiment tests a minimal immutable data boundary, not STEP
tessellation, production rendering or an approved product API. Neither
project is in the product solution or referenced by the renderer/Core/Worker.

- Double XYZ, explicit revision, declared unit/frame, zero-based winding
  convention (CCW outward in right-handed Z-up), indexed triangles, optional
  complete nonzero finite per-position normals and snapshot-local nonnegative
  face indices. Empty optional arrays mean absent, not inferred geometry.
- Size checks precede allocation; read-only wrappers own copies. Finite points,
  index range/cardinality, distinct indices, nonzero finite cross product,
  optional buffer lengths and bounds are checked. Cross product overflow or
  underflow to zero is conservatively rejected, not healed. Nonzero normals
  need not be normalized. Winding and physical unit provenance are producer
  obligations; the constructor cannot certify them from metadata.
- Experimental caps 4096 positions / 8192 triangles protect this synthetic
  probe; they are not measured production capacity limits or acceptance of
  arbitrary imported geometry. No serialization, Core ID mapping or GPU
  resources. The actual cube test declares unitless synthetic coordinates.

From desktop/experiments using the pinned Desktop SDK:
```sh
dotnet restore MPC.Mesh.Contract.Tests/MPC.Mesh.Contract.Tests.csproj
dotnet build MPC.Mesh.Contract.Tests/MPC.Mesh.Contract.Tests.csproj -c Release --no-restore --warnaserror
dotnet run --project MPC.Mesh.Contract.Tests/MPC.Mesh.Contract.Tests.csproj -c Release --no-build --no-restore
```

Acceptance: positive cube 8 vertices, 12 triangles, 36 indices, bounds [-1,1]
on all axes, six local face associations and outward winding; independent
negative and ownership cases all pass. Linux headless CI inspects both assets
graphs and the harness runtime dependency manifest. No NuGet package or CAD/
graphics dependencies. Existing Windows renderer gates are unchanged.

Product renderer adoption remains HOLD (distribution/license, maintenance
risk and physical GPU evidence). Later isolated adapter may consume a reviewed
snapshot only after its own Verify/New Build Gate. No merge authorization.
