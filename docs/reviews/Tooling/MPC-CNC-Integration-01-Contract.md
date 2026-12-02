# MPC–CNC Integration 01 — Motion Package Contract
Status: PROPOSED; Senior §46 re-review required. Date: 2026-11-30 (Europe/Istanbul).
Base: main 7aebe6d2de57916d76ea2d55aa88937120f5c6e0. CNC reference: V13 R7 final, frozen as inert UTF-8 source snapshots under reference/cnc-v13; see reference/cnc-v13/SOURCE-MANIFEST.json. These are review inputs, not a repository runtime release.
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
Registry key=packageId; value=complete-file hash. Same ID/different hash rejected. Same ID/same hash may be re-previewed and labelled repeat; never grants a second execution. First import registration is atomic and persistent in local app storage; unavailable/full registry blocks import, with no silent eviction. Preview history capacity 10,000 IDs; controlled administrative reset is audited and invalidates prior-session repeat guarantees. Browser storage may be cleared, evicted, edited or rolled back by users or the browser without a recoverable audit trail. Persistence is best-effort within an intact origin/profile, not tamper resistance. A fresh/empty store must show HISTORY UNAVAILABLE; no claim of complete prior history is permitted. Registry is not cross-device anti-replay. Production replay/dispatch authorization remains a future design.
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


## 9. Senior §47 revision — normative additions
These rules override any ambiguity above. Proposed contract only; implementations and cross-runtime vector results do not yet exist.

### B1 — Strict verification and dependency decision
Use pure Ed25519 with strict RFC 8032 encoding, plus the following explicit application restrictions: signature length 64, public key length 32, S < group order L; A must decode canonically, lie on curve, be nonidentity and in the prime-order subgroup, checked once at immutable trust-entry admission and again whenever key bytes/trust entry change. R must decode canonically; no separate R subgroup test is required because an admitted A and the uncofactored equation imply it. Enforce the uncofactored equation [S]B = R + [k]A. Reject small-order and mixed-order points. ZIP-215 permissive verification, batch verification, Ed25519ph and silent fallback are forbidden. “RFC compliant” alone is not a substitute for these acceptance predicates.
Proposed dependencies: .NET 8 NSec.Cryptography (SignatureAlgorithm.Ed25519, backed by libsodium); browser/JS @noble/curves (ed25519.verify with explicit {zip215:false}). NSec is an external dependency; not a .NET 8 built-in. No assertion is made that their default modes implement the complete application predicate identically. Native libsodium and managed/JS wrapper source versions, package hashes and transitive lockfiles must be pinned in a dependency-only verification spike before integration implementation; guard/subgroup APIs must be source-reviewed. If either dependency cannot implement the predicate through reviewed APIs, stop and revise the dependency decision; do not implement new curve arithmetic or relax acceptance.
Required committed byte vectors before integration: RFC8032 positive examples; S=L and S>L; noncanonical A/R coordinates and sign bits; identity, small-order and mixed-order A/R; wrong message/signature/domain prefix; 63/64/65 byte signatures and 31/32/33 byte keys. Record expected decision, both actual decisions, library/native versions and vector provenance. Any .NET/JS disagreement fails CI, even if one accepts a valid ordinary signature. Native WebCrypto is not a fallback.
Exactly 128 signature hex chars must pass the string-length gate (then undergo crypto verification); 127 and 129 fail. Corrupt/missing/duplicate/unreadable trust entries block. Verification end-to-end deadline: 2,000 ms per package, single concurrent verification; deadline starts before parsing, includes trust lookup/hash/signature. Browser work runs in a terminable Worker; .NET in a killable isolated process for hard deadline enforcement. Timeout produces VerificationTimedOut and no preview/output. This proposed limit must be measured on target Windows before acceptance; timeout tests use controlled stalls, not flaky wall-clock assumptions.
Primary references: https://www.rfc-editor.org/rfc/rfc8032.html ; https://nsec.rocks/docs/api/nsec.cryptography.signaturealgorithm ; https://doc.libsodium.org/public-key_cryptography/public-key_signatures ; https://github.com/paulmillr/noble-curves .
B1 design mode is specified here; dependency-version pinning and actual cross-runtime vectors remain mandatory implementation prerequisites, not completed test evidence.

### B2/B3 — Profile-owned approach/exit and rapid floor
No movement can start from an unknown/unreferenced machine position. Homing/reference and current machine XYZ, active tool length and machine-safe-Z validity must be confirmed by local setup; otherwise blocked. Merely commanding Z from an unknown coordinate is not safe.
A future profile-owned approach plan, separate from signed work-coordinate steps, must: (1) retract in machine Z only to configured safe machine Z, (2) traverse machine XY at that Z to the transformed package start XY, (3) move vertically to the package retract plane. After final package step, retract Z first to machine-safe-Z, then optionally park XY there; no simultaneous XYZ shortcut. Safe direction/axis convention must be explicit; v1 supports only Z+ away from stock. Never infer safe machine Z from travel maximum or packet retract height. Validate all approach/exit segments against limits and setup clearance; no G10 or double offset. Already-at-target segments may be omitted explicitly, not emitted as zero moves.
Local versioned setup adds rapidFloorWorkZUm (integer µm). All package G0 targets AND starting points must be at or above it; every point of every G0 segment must remain at or above the floor (>=). Below-floor motion is G1 only. retractZUm >= rapidFloorWorkZUm. Profile approach/exit must satisfy the equivalent transformed machine-space floor too. Missing floor/clearance/setup blocks planned approach; synthetic view may show package path only with APPROACH NOT VALIDATED and no machine-ready claim. A floor is not collision proof.
New tests: unhomed/unknown XYZ, safe-Z below current/setup clearance, flipped Z convention, missing setup, XY-before-Z, mixed-axis approach, approach overtravel, translated WCS and tool-length reference, floor exact/one µm below, G0 starts below floor, G1 crossing floor, exit Z-before-XY, no inferred/hidden NC segment.

### B4 — Spindle sequencing
Profile-owned plan starts with confirmed spindle stopped, approach at stopped spindle, then commanded spindleRpm/direction and confirmation of speed/direction before first G1. Without feedback/explicit modeled state the confirmation is NotChecked, never machine-ready. Keep spindle on throughout package steps; after final motion completes command spindle stop and confirm stopped before exit/park. Fault/abort enters controller-specific stop procedure, never blind automatic escape. Synthetic preview models events but sends no commands.
Tests: G1 before spindle readiness, wrong rpm/direction, stop before final motion, absent readiness feedback, final stop and abort/fault paths. Future golden post/readback checks include these events.

### B5/B6 — Correlation and browser history
requestId is a signed originating logical request/correlation UUID, stable across retries of that request; distinct from packageId (immutable content instance). A regeneration with changed motion uses a new packageId even if requestId is unchanged. Each local preview invocation has an unsigned local attempt ID outside the package and cannot change signed bytes. Neither requestId nor acceptedBy grants authority.
Browser history cannot prove global or tamper-proof replay prevention; the limitations in §5 are normative. Atomic registration uses a transaction; refresh, quota failure, reset and fresh browser profiles are tested. On erased storage there may be no durable evidence of erasure. Future production requires a separately reviewed authoritative execution ledger outside browser storage.

### B7 — Frozen V13 review baseline
Exact runtime sources, package metadata and test scripts are committed as .txt under reference/cnc-v13, with original relative paths and SHA-256 in SOURCE-MANIFEST.json. This prevents accidental browser/runtime activation in the MPC repository. Restore by removing the final .txt suffix into an isolated temporary directory, verify EVERY raw-byte hash before install/test; exclude node_modules. package-lock.json is retained for reproducibility, not dependency/security approval. No old generated results are frozen as new evidence. Prior 321/321 remains historical; no fresh test run is claimed.
This snapshot is not linked into MPC production, is not a license for NC execution, and does not remove V13's known limitations.

### B8 — Static preview isolation
New preview entrypoint must not import engine.js, generate(), any postprocessor or NC/export/dispatch module, directly or transitively. Move validation/rendering into a separately reviewed preview-only module if needed; V13 remains the unchanged baseline. A build dependency-graph test inspects all transitive imports and fails on forbidden modules and dynamic import/eval/script injection escape hatches. Build tests also inspect HTML script tags (including classic scripts), dynamically inserted scripts and bundled/global exposures. The preview page must never load the reference engine or posts and window.CNCEngine/window.CNCPost must be absent before and after loading, failure, navigation and reload. Bundle inspection checks forbidden entrypoints; runtime spies verify generate/post/export/dispatch are never invoked for synthetic input. No fallback on parse/signature/timeout failure. This is additional to UI/API capability enforcement.

### Revision disposition
B1–B4 and B7 design text added; B5/B6/B8 clarified in same revision. Source baseline hashes are recorded, not new runtime behavior. Senior re-review and final-head CI remain required before merge. Exact dependency pins, signed cross-runtime vector corpus/results and preview implementation are explicit next-slice prerequisites, not represented as complete.


## 10. Senior §48 follow-up and crypto gate disposition
C1: subgroup admission belongs to A at trust-entry ingestion, not every signature; R canonical decoding and strict equation remain mandatory. C2: snapshot provenance and stale internal labels are documented in SOURCE-MANIFEST.json; self-comparison in run.cjs is not independent regression evidence. C3: static tests cover script tags and forbidden globals as well as imports. C4: rapid floor consistently uses >=.
See MPC-CNC-Crypto-01-API-Gate.md: NSec-only candidate gate is BLOCKED following source review; cross-runtime vector execution has not occurred. No custom arithmetic, unreviewed native interop or dependency substitution is authorized by this follow-up.
