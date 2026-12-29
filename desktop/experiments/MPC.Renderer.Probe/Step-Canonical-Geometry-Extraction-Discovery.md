# MPC-UI-02-A07-V01 — STEP canonical geometry extraction discovery

Date: 2026-12-18 Europe/Istanbul. [VERIFY], documentation only.
Start / reviewed experiment HEAD: 44cc43922c73593b7ad4b721372ed267f6de03dd.
Reviewed Core baseline: 38c933218b7b323c3630afdc597e608dd3459017.

## Previous completion evidence

Exact-head CI 50276053588, all three jobs successful. Planar-face job
155070141657: Release 0 warnings/errors, net10 consumer/net8 canonical
dependency isolation PASS; 28/28 face and 14/14 solid cases PASS.
Box: 6 faces, 24 positions, 12 triangles, area 52, signed volume 24.
Tetrahedron: 4 faces, 12 positions, 4 triangles, area 20.810250,
signed volume 4. Synthetic units only, no STEP mapping/physical GPU evidence.

## Current boundary and evidence

Source reviewed at experiment HEAD; product paths unchanged from Core baseline.

- src/MPC.Application/Step/StepImportApplicationService.cs: Execute/ExecuteCore
  reads inventory, reads header for the signed-toroidal compatibility policy,
  creates semantic entities using StepSemanticHandlerCatalog, requires exactly
  one MANIFOLD_SOLID_BREP, resolves semantics, calls
  ImportUnitPrecheck.EnsureCompatible on that inventory and selected root,
  maps via StepCanonicalMappingOperation, assembles/validates/publishes via
  CanonicalTopologyAssembler. On completion returns StepImportResult with
  StepImportSummary counts and diagnostics only. The canonical Solid,
  operation identity index and assembly result are not returned.
- StepImportResult has explicit success/success-with-diagnostics/failure
  invariants. Existing Worker/summary semantics must remain unchanged.
- ImportUnitPrecheck and StepSemanticHandlerCatalog are internal to net8.0
  Application. Calling the public lower-level mapper from the net10 probe
  without that guard would bypass the Application admission boundary.
  ImportUnitPrecheck is local rejection only: selected 3D context mm/radian,
  optional steradian, rejection of unsupported conversions/transform bindings.
  It issues no evaluation permission or general normalization certificate.
- StepCanonicalMappingOperation.Map resets tracking on each operation,
  seals FaceIdentities only on success and resets on failure. Existing
  StepFaceIdentityIndex.TryGetFace(sourceId, out Face) provides exact
  reference linkage; no enumeration/reverse API. The semantic ADVANCED_FACE
  IDs already read by the mapping operation can be resolved and joined to
  actual Solid.OuterShell.Faces by reference identity with one-to-one coverage.
  Never zip face-list order to STEP entity order or use GUIDs across imports.
- CanonicalTopologyAssembler.Assemble returns Solid and PublishedTopology
  after builder.Verify/Publish. This is the candidate extraction point;
  no geometry is to be handed out before assembly succeeds.
- ManufacturingRegionImportService is a separate snapshot-based, per-face
  query (same bytes hashed and read; temporary file); only a ManufacturingRegion
  is returned, not a whole model. ValidatedRegionImportService/RegionSourceGate
  certifies source link only; material side is unverified. Do not simulate
  whole geometry with repeated manufacturing queries.
- InventoryEvidence.ImportSession.CaptureFromFile retains inventory from
  private captured bytes via the public StepDataEntityReader.ReadCaptured
  stream method and binds immutable evidence to the owner. It does not expose
  a canonical Solid. TargetBinding invokes the same unit precheck, but target
  observation is not an authorization to use geometry. Do not expose internal
  session storage, expand friend access, or reuse evidence as geometry.
  StepHeaderReader currently takes a file path, so privately snapshotting the
  source for both existing path readers is the bounded candidate where both
  inventory and header must refer to the same bytes; stream-only redesign
  and large-model memory optimization are separate work.

## First real CAD fixture — T001_PRISM.step

Repository path tests/MPC.Tests/TestData/Step/Golden/T001_PRISM.step,
blob 5eed707292c78111daed517613eec98eb7bcfff0.
Source record inspection (not an executed canonical import):
MANIFOLD_SOLID_BREP #63, CLOSED_SHELL #79, six ADVANCED_FACE IDs
#8, #30, #62, #76, #143, #174. Eight VERTEX_POINT records reference
CARTESIAN_POINT records #49, #17, #119, #117, #85, #72, #142, #20.
Nominal source-coordinate bounds x[-50,50], y[-40,40], z[0,20] with
floating-point residuals around 1e-14. Existing application test
Execute_T001Prism_ReportsCanonicalTopologySummary expects 6 faces,
12 edges, 8 vertices. Source contexts contain mm/radian assignments,
but the actual selected-root precheck must still execute on captured bytes.

Expected later mesh: 6 faces, 24 seam-separated render positions,
12 outward triangles, 12 associations, six source IDs with two triangles
each; nominal extents 100 x 80 x 20 mm, area 23200 mm^2 and volume
160000 mm^3. These are fixture reference expectations, not computed
results or certified dimensional/material-side evidence.
Test bounds/area/volume with explicit numeric tolerances after conversion,
not exact decimal equality. Preserve actual coordinates; no rounding,
unit rescaling, synthetic prism substitution or silent winding repair.

## Recommended next gate (A07-S01) — guarded canonical extraction

The missing capability is a geometry handoff, not a new parser.
Recommend a narrowly scoped, separate Application-side net8 operation
with shared import orchestration rather than duplicating ExecuteCore.
First candidate: refactor only the final successful path to obtain an
operation-scoped canonical geometry result (or equivalent bounded handoff)
alongside the existing summary; maintain the existing entry point's
signature, statuses, diagnostics and Worker transport. New result must
not keep geometry on normal summary-only calls or retain a global cache.
No net10 mesh/UI/renderer references from Application; no product renderer
adoption. Implement/review as its own Core-compatible PR from an agreed
baseline, with existing full Core CI and added regression tests. Exact
public/internal surface, memory ownership and branch/base to be confirmed
at this gate; no code change authorized by this document itself.

Proposed contract: private bounded source capture with SHA-256 computed
from the same bytes used for inventory/header; selected root, admitted
length-unit declaration, canonical Solid and read-only source-face identity
mapping, existing diagnostics. On failure no canonical geometry result.
Only map after admission, only hand off after successful assembly; ensure
mapping membership and cardinality by reference; no mapping operation,
mutable resolver/inventory or reader session crosses the boundary.
If private file snapshot is used, verify unique path, cleanup in finally
including failure, no input mutation and no second original-source read.
Never claim general physical-unit normalization or material-side approval.

Gate tests: T001 exact root and six-source-ID coverage, 6/12/8 canonical
counts, expected coordinate bounds, same-source fingerprint; repeated
imports preserve source IDs/fingerprint but fresh canonical identity;
unsupported unit/change of selected context, malformed/missing/multiple
root, absent/duplicate or unmatched face identity, failure/no partial
geometry and source snapshot consistency. Legacy import/Worker summaries
and diagnostics retain previous behavior and do not retain a geometry
payload. Core SDK stays pinned. After that dedicated gate passes, a
separate net10 experiment can consume admitted geometry, convert to an
explicit millimetre mesh (synthetic producer currently tags unitless),
and verify expected geometry and provenance before actual render evidence.
Current face/solid tolerances remain probe-only; do not relax to force PASS.

## Disposition

Verify-only; product source, dependencies, Worker transport and SDK unchanged.
Renderer product adoption remains HOLD for distribution/license terms,
maintenance and physical GPU acceptance. No merge, no local workstation action.
A07-S01 requires a dedicated New Build Gate; separate from graphics adoption.
Exact-head document CI remains required for discovery closure.
