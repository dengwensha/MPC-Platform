# MPC–CNC Crypto 02 — dual release-time key admission experiment
Date: 2026-12-02. Status: OBSERVATION ONLY; strict-signature source gate BLOCKED.
Base: main 3dc27076e226f02edf8e44ffab9de879bd965d2e; #150 merged per Senior §49, main CI322 SUCCESS verified.
No product integration, no production keys or trust-store updates. MPC_ACCEPTED and post/NC/download/dispatch remain disabled.

## Scope
Implements route (a) as isolated release-time measurement tooling. Key bytes must be independently admitted by corrected libsodium 1.0.22 and noble/curves 2.4.0 strict decode + non-small-order + isTorsionFree. Disagreement aborts before emitting a fixture trust store. The store is an ephemeral TEST-ONLY-NONPRODUCT artifact of public test-vector keys, not a reviewed production trust store. Application runtime has no reference to these tools.
A separate source-only investigation covers route (b), BouncyCastle. Route (c) product P/Invoke fallback was not implemented. ctypes here is only offline release-time/native measurement, not a new product binding.

## Inputs and pins
tools/cnc-crypto-release-01/dependencies.lock.json pins exact package versions, archive SHA-256 and selected DLL/SO content hashes:
- libsodium NuGet 1.0.22; native loaded version must equal 1.0.22.
- NSec.Cryptography 26.4.0, signature harness only.
- @noble/curves 2.4.0 and its exact @noble/hashes 2.4.0 dependency.
- upstream Wycheproof and Taming raw inputs, content-pinned; changed remote content is rejected, not refreshed silently.
Preparation downloads archives, checks hashes and extracts only measurement inputs. It does not add any product PackageReference or alter the solution.
NSec 26.4.0 targets net9.0; NSec25.4.0 targets net8.0 but declares native [1.0.20.1,1.0.21). Rather than override the dependency range, the isolated Windows signature HARNESS targets .NET9. MPC remains .NET8. Successful harness results would not prove .NET8 product compatibility or approve a framework upgrade.

## Source review
libsodium 1.0.22 core_ed25519.c: is_valid_point checks canonical encoding, small order, decode/on-curve and main subgroup. open.c enforces canonical S, rejects small-order R/A, computes double-scalar result and compares its canonical bytes with R. Its admission is cached per distinct key in offline tooling.
noble point admission uses the library public Point.fromBytes(...,false), isSmallOrder(), isTorsionFree() and canonical roundtrip. No custom curve arithmetic/signing is present. The Q+(0,-1) fixture is BASE plus the order-2 point using noble's own Point.add; its expected admission is false.
**Important new source gate:** noble2.4.0 verify, even with zip215:false, returns RkA.subtract(SB).clearCofactor().is0(). This is a cofactored equation. It does not by itself establish the contract's uncofactored equation; admitting A to the prime-order subgroup does not fix arbitrary torsion in R under a cofactored verifier. Thus passing the present corpus cannot qualify this verification API. No extra R subgroup check or custom verification wrapper was silently introduced. A prime-A/mixed-R distinguishing vector remains required before candidate selection.
Source file hashes are recorded in tools/cnc-crypto-release-01/source-hashes.json; package archives pin the reviewed JS bytes.
NSec26.4 import/Verify source was already bounded in Crypto01. Its signature path is measured here only after dual-admitted fixture keys; no new runtime subgroup API is claimed.

## Parallel BouncyCastle source investigation
Pinned upstream source: https://raw.githubusercontent.com/bcgit/bc-csharp/release-2.6.2/crypto/src/math/ec/rfc8032/Ed25519.cs .
Observed SHA-256 ef2907f279d530213b2820c097b585dd574b3f3da5e4c94856146774e832bfad.
ValidatePublicKeyFull(ReadOnlySpan<byte>) calls CheckPointFullVar, DecodePointVar and CheckPointOrderVar. The latter multiplies by the group order through internal library code and checks neutral element. A full-validation API therefore exists in this inspected source, unlike the NSec-only import path.
This is not yet dependency selection: exact managed package pin/runtime compatibility, full verification path, scalar/canonical equation behavior and cross-vectors still require review/execution. No BouncyCastle binary is introduced by this experiment.

## Corpus and expectations
235 observations = 210 Wycheproof + 12 Taming + RFC8032 §7.1 test1 + 12 explicit boundaries.
Wycheproof valid maps true; invalid and acceptable map false under this explicit strict-key-admission application policy. Taming expected false follows the upstream README: small/mixed/noncanonical A in cases0-5/8-11; out-of-range S in6-7. Cases are not relabelled to match observed output.
Explicit boundaries include S=L/L+1, noncanonical A/R, identity/order2/mixed Q+(0,-1), short/long key and signature, wrong message. Signature-length checks occur before library Verify.
Normalization is checked against the content-pinned upstream corpus on every run; IDs/counts/order are checked.
Source corpus does not exhaust strict uncofactored verification. Canonicalization/manifest signing/domain-prefix/2s package-deadline tests are outside this narrow vector harness and NOT complete.

## Execution evidence
Linux local: 235/235 expected native and JS results, dual admission agreement; three staged-input tamper controls reject modified native DLL, managed DLL and JS source. No local dotnet executable exists, so .NET column is NOT_RUN. Recorded Linux comparison.csv/summary.json are partial evidence, not PASS for crypto acceptance.
Windows workflow adds an isolated job: content-pinned preparation, native + JS admission, fixture-store creation, .NET9 NSec signature observations and expected/.NET/JS comparison CSV/JSON. Mismatch fails the job; actual loaded Windows native DLL hash is checked. Artifact uploaded even on failure. Windows observation workflow run 46843068020 on measured code head bd99979382dc52193e1a0a68633fc543182307c4 completed successfully:235/235 expected/native/.NET/JS,3/3 negative controls. Artifact ZIP SHA256 2e7d41533ecc776745bbb59c31f7a9186b33e95b90d5506199f35d13ded1d82f independently checked; all235 rows independently compared. Frozen Windows comparison/summary/validation records are under evidence/Crypto02/Windows. Subsequent evidence-only commit changes no measurement code; final-head repository CI still required.
summary.json always declares contractConformance:false and sourceGate BLOCKED regardless of a zero-mismatch corpus. Green CI means harness regression checks pass, not contract acceptance. No product build/test gate is waived; existing full validation remains required.
SDK/Node/Python versions are recorded, while package/native content is locked. Tool SDK selection is not a product runtime decision.

## Reproduce
From tools/cnc-crypto-release-01:
1. python prepare.py
2. python negative-controls.py
3. python run.py (Windows x64, .NET9 SDK, Node>=22/Python installed).
Linux source/key comparison only: python run.py --without-dotnet.
Use an isolated disposable directory. No secrets are requested. Restore any tamper control bytes in finally; source inputs remain unchanged.

## Senior questions
1. Accept route(a)'s bounded dual-admission observation and content pins as a basis to continue?
2. Confirm noble verify's cofactored equation is a source-level blocker for the uncofactored contract, despite235 matching observations?
3. Should the next investigation prioritize the identified BouncyCastle full-key API and a separately selected JS strict-verification API, or separately review an explicit R subgroup guard using existing library APIs? Neither change is authorized/implemented here.
4. Is isolated .NET9 measurement acceptable given net8 product compatibility remains unproven?
No merge/crypto completion or production acceptance is requested before review and final-head CI.
