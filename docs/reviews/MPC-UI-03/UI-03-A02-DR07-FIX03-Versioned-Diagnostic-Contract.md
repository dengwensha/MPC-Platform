# MPC-UI-03-A02-DR07-FIX03 — Versioned diagnostic contract [HARDEN]

Date: 2026-12-21. Start `9e0030d8e0b3bbcb4a73afa01b2b7f3481f6bfc2`. FIX02 exact-head transport 50819030283, renderer 50819030169, Full Validation 50819030166 all success; 12 face records and 10 new trim rejections observed. DR8-N02 technically verified in admitted fixture scope, independent delta review pending.

Verify-first: v2 Worker returns 2/3/4/6 only; exit 3 conflates payload, arc segment and sphere dense caps. Existing MPR2 success reader rejects every nonzero exit and cannot supply a diagnostic. Legacy v1 unsupported result and all mesh/profile/evidence layouts stay unchanged.

Minimum intervention: separate MPD1 diagnostic-only sidecar `failure-v2.bin`, schema 1, 68 bytes, little endian. Layout: magic/version/op (12), request ID (16), SHA256 of original canonical request header (32), stable diagnostic code (4), expected process exit (4). No free text, exception paths, native details, or payload. Structurally valid request header is captured once before input validation; malformed header cannot yield a bound diagnostic. Parent verifies independently retained op/id/request digest, exact length, schema, code/exit pairing, observed terminal/current/not-cancelled/nonzero exit, and absence of success header and mesh. Success parent checks no sidecar. No authentication claim.

| Wire code | Stable reason | Exit |
|---|---|---|
| 1 | InvalidSource (bound header, invalid/missing source) | 2 |
| 2 | ModeMismatch | 2 |
| 3 | PayloadLimit | 3 |
| 4 | SegmentLimit | 3 |
| 5 | DenseLimit (sphere only) | 3 |
| 6 | UnsupportedGeometry (fixture admission) | 4 |
| 7 | ImportRejected | 4 |
| 8 | QualityRejected | 4 |
| 9 | InternalFailure | 4 |

No packet on OOM; parent observes existing reported exit 6 only, not proof of OS denial. Any other missing packet is UnboundFailure, not a guessed geometry reason. Partial/contradictory output fails closed. I/O failure creating diagnostic does not turn failure into success. Unrecognized internal failures map to generic code 9; source-stage I/O maps to invalid source (exit 2). No retry or resource-limit relaxation.

Acceptance: 9 code round trips, 21 malformed/stale/terminal/conflict/family negative cases, 2 missing-packet classifications; 10 actual Worker bound failure cases, 1 malformed-header unbound case; five unchanged success evidence sets and all legacy gates. All three workflows required. Local build not available; exact candidate CI pending.

Scope: DR7-N01 v2 diagnostic consumer prototype only; legacy v1 diagnostic coverage, product/UI admission and actual v2 OOM/crash/timeout/close-drain qualification remain open (DR7-N02 and subsequent). No Viewer changes, no geometry additions, no core/main/foundation change, no merge. Independent review required before closure.
