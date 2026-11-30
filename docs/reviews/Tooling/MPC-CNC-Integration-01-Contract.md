# MPC–CNC Integration 01 — Motion Package Contract
Status: PROPOSED; Senior §46 re-review required. Date: 2026-11-30 (Europe/Istanbul).
Base: main 7aebe6d2de57916d76ea2d55aa88937120f5c6e0. CNC reference: uploaded V13 R7 final; not a repository release.
Documentation only. No producer, importer, adapter, wire or runtime changes are authorized by merging this document.

## 1. Scope and release gates
First implementation: signed SYNTHETIC_PREVIEW packages, one operation, one tool, XYZ absolute coordinates, G0/G1 only, MM/G94, one G54–G59.
Preview shows an unavoidable SYNTHETIC — NOT FOR MACHINING watermark. No postprocessor invocation, NC preview/text/export/download or machine dispatch is available through this path. UI disabling alone is insufficient: capability checks belong at output boundaries, and no fallback may call the V13 NC-producing generate() API. A preview-only boundary must be reviewed before implementation.
MPC_ACCEPTED is reserved, never issuable or consumable in v1. M2 and #141 are prerequisites, not sufficient authorization: closing them does not unlock the class automatically. A separately reviewed release, production trust policy, validated motion producer, controller acceptance and dry-run are also required.
SourceLinkMatched and Worker Succeeded must never imply machining eligibility. Existing v1.0/v1.1 Worker contracts remain unchanged. A future separately versioned Worker reference may contain only package ID and complete-file SHA-256; not an embedded package.

## 2. Exact wire shape and canonical representation (MC-C14N-1)
One uncompressed UTF-8 JSON file, no BOM, invalid UTF-8 rejected, no whitespace or trailing newline. Only these ordered top-level members: manifest,tool,motion,signature. Objects below use the exact member orders stated here. Arrays retain order. Unknown/missing members, duplicate decoded keys at any depth, null, non-ASCII strings, escaped strings, leading zero integers, -0, fractional/exponent numbers, NaN and Infinity are rejected. No generic JSON.parse-before-duplicate-check path.
Strings use only unescaped ASCII [A-Za-z0-9_.:/-], with enums and patterns further restricted below; every string <=128 characters. JSON integers use 0 or -?[1-9][0-9]*. No booleans are used. Received bytes must equal reserialization under this specification. Hashes: SHA-256 of canonical UTF-8 bytes, lowercase 64 hex.
Parser limits before object materialization: <=8,388,608 bytes, depth <=12, strings <=128 chars, tokens <=1,000,000, moves 1..10,000. File length must be checked before read; streams stop on byte limit+1. Enforce move/token/depth limits during parsing, not after array allocation. Limits are proposed protocol ceilings, not #141 performance acceptance.
All coordinates/lengths are integer micrometres in [-1,000,000,000,+1,000,000,000]. Tool diameter 1..1,000,000 µm. Feed integer mm/min 1..100,000; spindle integer rpm 1..100,000. Protocol ranges do not override selected machine limits.
Exact schema version "1.0"; every other version is rejected, including unknown minor versions.

## 3. Objects and semantics
Manifest member order:
schemaVersion,packageId,requestId,acceptanceClass,sourceSha256,evidenceRef,policySetSha256,producerBuildId,toolSha256,motionSha256,keyId,machineHint,requirements.
schemaVersion="1.0"; acceptanceClass="SYNTHETIC_PREVIEW" only.
packageId/requestId lowercase UUID D format; synthetic fixtures may use fixed UUIDs. sourceSha256/policySetSha256 are 64 lowercase hex. evidenceRef/producerBuildId/keyId are nonempty restricted ASCII identifiers. Synthetic evidenceRef identifies a test fixture, never a real CAD approval.
machineHint is "NONE" or a local machine profile ID; mismatch with operator selection blocks; never auto-select.
requirements ordered fields: boundsUm,maxFeedMmPerMin. boundsUm order: minX,minY,minZ,maxX,maxY,maxZ. Bounds cover start plus all targets; independently recomputed extrema and maximum G1 feed must match exactly. At least one G1 is required.

Tool member order: id,diameterUm,lengthCompensation.
id="T01" in v1. lengthCompensation="LOCAL_SETUP_REQUIRED"; package supplies no tool-length value or H register. Tool table has exactly one entry represented by this object. CNC local setup owns measured length, register mapping and setup revision. Missing information is NotChecked; no production eligibility follows.

Motion member order:
operationId,units,coordinateMode,feedMode,wcsId,spindleRpm,spindleDirection,retractZUm,startUm,endUm,steps.
operationId nonempty restricted ASCII; units="MM"; coordinateMode="ABSOLUTE"; feedMode="MM_PER_MIN"; spindleDirection="CW" or "CCW"; wcsId one of G54..G59.
Point object order x,y,z, all integer µm.
startUm.z=endUm.z=retractZUm; endUm equals final target. No hidden generated approach/retract segment. All moves explicitly represented and checked. "Safe height" is a declared setup plane, not proof of fixture clearance.
Step member order: kind,toUm,feedMmPerMin. kind="G0" requires feedMmPerMin=0; kind="G1" requires positive integer feed. Step start is previous target (first=startUm). Equal consecutive points are rejected, so detached from/to pairs cannot exist.
First and last steps must be G0 vertical Z moves with unchanged XY; start and end at retract plane. Intermediate G0: either vertical Z, or horizontal XY at retract plane; mixed XYZ rapid rejected. This constrains transfers but does not establish collision safety.
No arcs, rotations, extra axes, incremental mode, cutter-radius compensation, cycles, second operation, tool change, coolant or embedded G-code.

## 4. Hash/signature and key lifecycle
toolSha256=SHA256(canonical tool object); motionSha256=SHA256(canonical motion object).
Signature object member order: algorithm,value. algorithm="Ed25519"; value is 128 lowercase hex characters (64 raw signature bytes).
Sign exactly ASCII "MPC-CNC-MOTION/1.0\n" followed by canonical manifest UTF-8 bytes, using pure Ed25519, not Ed25519ph. Manifest binds tool/motion hashes, source, evidence/policy reference, build ID, IDs, key ID, acceptance class and requirements. Signature excluded from its own input. Complete-file SHA-256 is separate.
Verifier recomputes object hashes, resolves keyId only through its pinned local trust store and verifies signature. No supplied public key, URL, certificate or algorithm negotiation.
Trust entry: key ID, 32-byte public key, TEST/PRODUCTION environment, permitted acceptance classes, ACTIVE/REVOKED state, authorized producer build IDs and policy hashes. v1 has TEST entries only; production mode rejects every test key/package.
Test private keys generated for fixtures remain outside repository/build artifacts; only public keys and signed fixtures may be committed. Production private key generation/storage/signing service is not implemented or authorized by this document.
Key rotation requires a reviewed trust-store release with a new ID; no ID reuse, no package-driven trust updates. Revocation requires signed application/trust-store release; offline v1 has no real-time revocation claim. Unknown/revoked key or unreadable trust state blocks preview. Future production requires a separately reviewed freshness/revocation mechanism. Signature authenticates an authorized key, not geometric truth or an approved build by itself.

## 5. Verification and replay
Order: bounded read -> strict structural/canonical parse -> schema/class/range checks -> hashes -> pinned-key authorization/signature -> evidence/policy/build checks -> package-ID registry -> local setup/profile comparison -> recomputed requirements -> preview capability.
Any failure returns structured rejection with no preview/NC output. Reasons have deterministic stage order; memory limits may terminate early with a single bounded reason.
Registry key=packageId; value=complete-file hash. Same ID/different hash rejected. Same ID/same hash may be re-previewed and labelled repeat; never grants a second execution. First import registration is atomic and persistent in local app storage; unavailable/full registry blocks import, with no silent eviction. Preview history capacity 10,000 IDs; controlled administrative reset is audited and invalidates prior-session repeat guarantees. Registry is not cross-device anti-replay. Production replay/dispatch authorization remains a future design.
Synthetic trusted fixture catalog maps evidenceRef to sourceSha256 and policySetSha256; mismatches reject. No local source bytes means source content is not independently verified; label fixture reference only. Real evidence is not accepted under synthetic catalog.

## 6. CNC profile/setup and adapter boundary
Operator selects versioned local machine and post profiles; no limits from package are authoritative. Work-space and machine-space limits are separate. Machine-space = work-space + selected WCS translation for v1, with local axis conventions/tool-length reference explicitly validated by setup. No rotations, G10 or offset application to NC coordinates.
Missing machine/profile/setup/offset/tool-length data remains NotChecked and visible. Declared machine hint mismatch blocks. Out-of-travel or excessive feed/spindle blocks even preview. All required checks must Pass before any future production output; Collision NotChecked cannot be interpreted as Passed.
The adapter converts µm to mm only at the V13 boundary; retains original signed package and hashes. V13 acceptanceRef does not confer trust. V13's combined machineLimits semantics and generate()-produces-NC behavior need explicit separation before adapter implementation. Local setup/post/machine selection hashes must be included in any future output receipt; changing them invalidates cached results.
Future output receipt binds complete package hash, setup/machine/post revisions, engine/build ID, NC SHA-256 and checks; not an authority to run a machine.

## 7. Acceptance matrix (required, not yet executed)
| Group | Required cases |
|---|---|
| Canonical | Fixed byte/hash/signature golden vectors independently verified by .NET and JS; fixed IDs/build/key/input produce byte-identical output; key order/whitespace/BOM/escape/exponent/-0/fraction/duplicate decoded key/unknown or missing field rejected |
| Bounds/parser | Exact byte/move/depth/token/string limits and limit+1, truncated JSON, malformed UTF-8, streaming unknown-length overflow; demonstrate rejection before excessive allocation |
| Trust | No signature, corrupted signature, wrong/unknown/revoked key, test key in production, algorithm substitution, edited class and recomputed hashes, altered source/tool/moves/policy/build/key ID |
| Gate | MPC_ACCEPTED always rejected even with valid signature or forged M2/#141 declarations; SourceLinkMatched never promoted; test catalog source/evidence/policy mismatch |
| Replay | Same ID/same file repeat, same ID/different signed file, restart persistence, concurrent first imports, unavailable/full registry; reset boundaries visible |
| Motion | Inch, extra axis, arc, incremental, second operation/tool/change, embedded NC, NaN/infinite/overflow/zero/negative feed, zero-length step, invalid safe start/end, mixed rapid, missing retract and malformed tool |
| Requirements | False bounds/max-feed, missing profile, hint mismatch, machine overtravel, feed/spindle above profile, invalid/missing WCS or length setup |
| Adapter | Exact expected mm endpoints/tool/feed, no offset double-application, no hidden retract; invalid input never reaches motor; all seven V13 check statuses preserved truthfully |
| Preview isolation | UI/API/export/keyboard/reload/cache and post fallback attempts cannot expose NC or dispatch synthetic input; watermark remains visible |
| Regression | V13 321 tests are historical baseline only; rerun actual suite for implementation, independent expected outputs rather than self-comparison; Windows/browser coverage recorded separately |
| Future post | Separate production PR: per-profile golden NC and independent G-code readback of coordinates/feed/WCS/tool/spindle and modal state; tolerance <=0.001 mm for 3-decimal mm output, unsupported semantics reject |
| Physical | Before first machine run: selected-controller review, measured WCS/tool length and fixture setup, travel/clearance verification, approved dry-run above stock at reduced override with operator stop access; signed checklist and bounded outcome required |
No tests/build/CI have been executed for an implementation: none exists. Document merge still requires final-head repository CI and Senior approval.

## 8. Senior §46 disposition and decisions requested
Canonical form: §§2–3. Signature/key management: §4. Closed acceptance class and M2/#141: §1. Expanded tests: §7.
Please decide: (1) canonical byte grammar/limits and .NET–JS vectors sufficient? (2) signed manifest and pinned-key/revocation boundaries adequate for synthetic-only scope? (3) v1 acceptance class closed strongly enough? (4) start/end/rapid/tool-length rules sufficient? (5) replay semantics honest and implementable? (6) preview-only isolation from V13 NC path sufficient? (7) test matrix and deferred post/dry-run gates sufficient?
Approval is for this contract only, not production acceptance, M2/#141 closure, controller safety or implementation merge.
Start: 7aebe6d2de57916d76ea2d55aa88937120f5c6e0; Reviewed: document PR head to be recorded in request; Closing: none; Branch: docs/mpc-cnc-integration-01; Date: 2026-11-30.
