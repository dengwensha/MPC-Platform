# MPC-UI-02-A07-S01 — Guarded canonical geometry proof

Date: 2026-12-18 Europe/Istanbul. [NEW BUILD], test-only draft.
Start / reviewed Core main: f7f6432c55fbac1ca933c470bcf2915c37d65c47.
Main push full validation run 50045058538 PASS.
UI discovery commit 3c65a12829ba9afb24bc2094017c0574cba8eeb8,
exact-head CI 50277082645: all three jobs PASS.
UI foundation differs from Core main only by 13 Desktop/workflow paths.
The Core branch is independently based on current main, not the unmerged
renderer/desktop stack.

## Verify / New Build Gate

The A07-V01 recommendation proposed an Application geometry handoff sharing
the existing import flow. Additional Core inspection found an explicit source
pin: ImportUnitPrecheckManifestTests.ReviewPinsGuardAndBothCallerBoundaries
pins StepImportApplicationService.cs (SHA-256
491610DD09B28C611CBEDEC733085274896923EEE5368993E26E2E255ECB4023)
as well as the guard and ManufacturingRegionImportService. This is a review
boundary, not a test to update just to get green CI. No pin or production path
change is made. Renderer product adoption is still HOLD; other B6 experiments
remain independent. No product capability or branch merge authorized.

BUILD JUSTIFIED for a narrower **test-only** proof: use the existing
MPC.Application.Tests friend assembly and actual net8 reader, header policy,
semantic catalog, selected-root unit guard, canonical mapping, topology
assembly and exact source-face lookup on the same privately owned input bytes.
The harness intentionally exercises component orchestration in tests only;
it is not a second public STEP import API, a replacement reader or the
proposed production shared pipeline. Actual sealed guard and source identity
index are used, not mocked or bypassed. No new friend, package, project,
workflow, SDK, Worker, or product source changes.

## Acceptance

12 xUnit cases (four facts, eight theory cases):
- T001 real fixture, SHA-256 from its exact bytes, root #63, 6/12/8
  faces/edges/vertices, 6 loops, closed shell, planar straight-edge quads,
  no holes, exact membership of source IDs #8/#30/#62/#76/#143/#174 by
  canonical face reference. Bounds x[-50,50] y[-40,40] z[0,20] within
  decimal tolerance; immutable identity table; legacy summary parity.
- Repeated captures preserve fingerprint and STEP identity but not canonical
  object/GUID identity. Changed original source cannot change the already
  captured bytes; independently captured incompatible source fails.
- Six negative unit/context cases (metre, inch, degree, missing angle,
  transformation, two representations) must fail through the actual guard;
  missing/multiple root and malformed input cannot return geometry.
- Test-only capture clone, cap 1 MiB, private unique temp directory for
  header reader, stream for data reader, cleanup in finally including failure.
  Not a measured production memory policy or new capture service.
  Existing full Core build, regression and real-corpus workflow must pass
  unchanged; source-pin tests remain intact.

The result exists only inside the test process. No public canonical delivery
contract, no transport or experimental net10 consumer yet. No geometry
returned from the production summary path; no claim of physical/dimensional
or material-side qualification. A separate reviewed change is needed to
share the actual production import pipeline and define the stable handoff.
Do not silently update the protected RU source hash: independent review
and explicit approval of that changed boundary before product PR merge.
A07-S02 candidate after proof: design/review minimal shared handoff, then
admitted millimetre tessellation and rendered STEP evidence in an isolated
consumer. This draft can be reviewed without weakening existing protections.
