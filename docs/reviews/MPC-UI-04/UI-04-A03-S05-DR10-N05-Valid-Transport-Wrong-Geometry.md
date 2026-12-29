# MPC-UI-04-A03-S05 — DR10-N05 valid transport, wrong geometry [HARDEN]

Date: 2026-12-22. Start/Reviewed: fbf1cb856f523deb6e13fd4329029463033d386f.
Branch: feature/MPC-UI-04-A03-reference-manifest (draft PR #182).

S04 FIX01 exact-head success: Mesh Transport 51077194064, Renderer 51077194216,
Full 51077195100. Isolated mesh 154/154. Four actual producer cases verified:
radial maxima 0.009883511496738606 and 0.0018828680552047672 mm for the
second pose, 0.009883511951315427 and 0.0018828685186562666 mm at large
translation. Plane maxima <= 4.269e-10 mm; all declared limits satisfied.
This is bounded prototype evidence for DR10-N04, not new source admission.

## DR10-N05 negative qualification

The accepted oblique source is imported/tessellated in the actual isolated
Worker. Only the existing opt-in CI fault build exposes a wrong-radius mode.
After normal production, before encoding, expand transverse coordinates by 2%
(50 -> 51 mm), preserving topology, face links, profile and inspection source.
The normal encoder computes actual content/request/payload hashes, returns
success header and exit zero. No mutation in the parent and no forged SHA.

In the actual Viewer integration probe, use the fault executable for one
extra absent-angle request. Require distinct content hash, successful envelope,
decode and independent inspection; independent audit must reject specifically
OBLIQUE_AUDIT_RADIAL. Require LoadFailed, zero visible triangles, no published
source fingerprint, no additional preview, no outstanding load. Verify fault
type absent in normal assembly and present in fault assembly. Retain prior
three audits, lifecycle, close/drain and all other workflow controls; absent
profile now has seven calls instead of six. New evidence required in CI.

No new admission, renderer, product dispatch, profile/tolerance policy or
production fault path. Viewer remains probe-connected; this is not an
authentication or product security claim. Physical validation not performed.
Product HOLD. New CI pending.
