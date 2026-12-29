# MPC-UI-02-A06-S01 — Canonical planar face tessellation probe

Date: 2026-12-18 Europe/Istanbul. [NEW BUILD], isolated experiment only.
Start / reviewed: 72799eeaf75448299ea6718ddec36da0caa7530d.
A06-V01 exact-head CI 50274541487: both prior jobs PASS.
BUILD JUSTIFIED: existing neutral snapshot and renderer consume known synthetic
triangles; canonical Face to triangle conversion does not exist in that boundary.
See ../MPC.Renderer.Probe/Canonical-BRep-Mesh-Discovery.md.

- One net10.0 headless executable consumes actual net8.0 Geometry and Topology
  types plus the existing neutral mesh contract. No user workstation, product
  source/solution, SDK pin, package lock, renderer, importer or Worker change.
  New CI job installs both reviewed SDK pins; SDK, build and dependency checks
  precede conversion cases. Existing two jobs remain unchanged.
- Bounded synthetic triangle/quad: unitless right-handed Z-up; one plane,
  straight trimmed edges, strict convexity, no holes. Endpoint distances to
  plane and supporting line checked, edge-use endpoints and loop-use direction
  applied, face-oriented plane normal checked against every turn and emitted
  triangle. Opposite or ambiguous winding is rejected, not healed.
- Synthetic absolute envelope 1e6, length/distance tolerance 1e-8 and signed
  cross-product tolerance 1e-10 (squared units). Conservative test limits,
  not production geometry/scale tolerances. Large line origins outside the
  envelope are rejected even if the trimmed segment would fit.
- Revision and snapshot-local face ordinal supplied explicitly; output contains
  per-position oriented normals and per-triangle face association.
- 28 named cases: triangle/quad, orientations including reversed/mixed edge
  uses and reversed loop/face uses, oblique plane, area/bounds/association,
  immutable output; unsupported surfaces/edges/holes, bad supporting line,
  nonplanar/concave/bow-tie/degenerate/duplicate, counts, range, invalid identity.
  1000 repeated conversions are observed as timing evidence only.
- No STEP import or general triangulation, no curved/concave/holed faces, no
  production claim. Full probe CI required; product renderer adoption remains
  HOLD for distribution/maintenance and physical GPU evidence.

Run from desktop/experiments with both SDKs installed:
```sh
dotnet restore MPC.PlanarFace.Probe/MPC.PlanarFace.Probe.csproj
dotnet build MPC.PlanarFace.Probe/MPC.PlanarFace.Probe.csproj -c Release --no-restore --warnaserror
dotnet run --project MPC.PlanarFace.Probe/MPC.PlanarFace.Probe.csproj -c Release --no-build --no-restore
```
