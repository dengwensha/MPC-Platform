# MPC–CNC Crypto 01 — API gate
Date: 2026-12-02 (Europe/Istanbul). Status: BLOCKED at .NET key-admission API gate.
Base: 54a6e46faff77bdb3b6ae925f4999ce2e40ffce7; main CI320 SUCCESS independently verified.
Authority: Senior §48 permits isolated crypto verification, with stop if subgroup API cannot be found.
No src/tests/workflow changes, package installation, runtime integration, signing keys or production capability.

## Scope and result
Investigated NSec public-key admission from source, not runtime signature equivalence.
PublicKey.Import/TryImport delegates to Ed25519.TryImportPublicKey; Ed25519 uses its formatter. PublicKeyFormatter.TryImport checks size/header, then Deserialize. Ed25519PublicKeyFormatter.Deserialize copies key bytes. The inspected import path does not test curve/subgroup membership.
Across the inspected C# source trees for tags 24.4.0, 25.4.0 and 26.4.0, searches for subgroup/torsion/is_valid_point found no matches. Public API documentation offers import/export but no documented subgroup-admission validation method. Source-path review, not just search absence, supports stopping this NSec-only candidate.
VerifyCore delegates to crypto_sign_ed25519_verify_detached; signature verification must not substitute for once-per-key trust admission.
This does NOT assert that every possible .NET library or reviewed native binding is unsuitable.

## Reproducible source identity
Source archives were downloaded and read without package installation. These are observed source archive hashes, NOT NuGet or native binary pins and NOT accepted deployment dependencies.
| Tag | Archive SHA-256 |
|---|---|
| 24.4.0 | f60663ef72168728a5a7f0e96ca21dbb8e68e0a0606ff1681a08b117e4335d21 |
| 25.4.0 | f6ae9c59e0718f56c7923eebe0124d52ee33d6f634db70bf159cc9c6a63af110 |
| 26.4.0 | db30143e36cc3d96c450a756e4bc7103448c8236a599dd37fa4595439b5da2b8 |

Archive URL template: https://codeload.github.com/ektrah/nsec/tar.gz/refs/tags/TAG .
26.4.0 inspected file hashes:
```json
{
  "nsec-26.4.0/src/Cryptography/Ed25519.cs": "6f6ff7ad64f8abae0f7d84e9c3523e128a981dfffc31c27e9df200d82ec4472b",
  "nsec-26.4.0/src/Cryptography/Formatting/Ed25519PublicKeyFormatter.cs": "040cbc7f00dacdaefeaf3156a52a292935f563893d10ef50ea8d7a2eb5fad93a",
  "nsec-26.4.0/src/Cryptography/Formatting/PublicKeyFormatter.cs": "5cdd8f8b64663bc5a7a9a109376a16ab5071ea74342931e70f6f2e4324eccd2b",
  "nsec-26.4.0/src/Cryptography/Formatting/X25519PublicKeyFormatter.cs": "5f7174d342b5df3dc45e6beb1065e5731d8c9829428f45735707e996d97ee3ce",
  "nsec-26.4.0/src/Cryptography/NSec.Cryptography.csproj": "66a6fe16651d6ba59e68879b354ac1455e7ca44b83664f97d017f8eee702bb8b",
  "nsec-26.4.0/src/Cryptography/PublicKey.cs": "f7951cd1ab6f63e608e193bfd53e0b5867615c733663ffb91b930ca2ce58266b",
  "nsec-26.4.0/src/Interop/Interop.Sign.Ed25519.cs": "bd75fe019906e84640eb45026546725ed8fe765607447fdb8b514600b89e923f"
}
```
Tag URLs are mutable references: verify the recorded bytes; mismatch stops reproduction.
24.4.0 project native range is [1.0.19,1.0.20); 25.4.0 [1.0.20.1,1.0.21); 26.4.0 [1.0.22,1.0.23). No range is a deployment pin.

## Native API finding, not an authorized workaround
libsodium documents crypto_core_ed25519_is_valid_point as a canonical/on-curve/non-small-order/main-subgroup predicate. Its current docs also warn that versions <=1.0.20 could accept mixed-order points. Accordingly, simply importing an older native function is not sufficient.
NSec-only exposure of this predicate was not found in the inspected sources. Adding direct P/Invoke, another wrapper, another managed library or changing the accepted predicate requires a separately reviewed dependency decision. No home-made curve arithmetic and no silent relaxation.

## Verification limits
No dotnet executable was found in this execution environment. No .NET build/runtime tests or .NET/JS vectors were run. JS-only execution would not meet cross-runtime acceptance and was not represented as progress toward PASS.
| Required evidence | Result |
|---|---|
| .NET trust-admission API through selected NSec surface | BLOCKED |
| Managed/native/JS package binary version/hash locks | NOT COMPLETED |
| Expected/.NET/JS table for Wycheproof and Taming the many EdDSAs | NOT RUN |
| Windows runtime/native loading | NOT RUN |
| Two-second verification deadline | NOT RUN |
Source gate outcome is a bounded negative finding, not completion of crypto acceptance.

## Senior decision requested before resuming
1. Accept the bounded NSec-only API gate finding?
2. Authorize a separately reviewed minimal native binding to a source/binary-pinned libsodium predicate, or investigate a named managed alternative with a documented full-key-validation API? Neither option is chosen/implemented here.
Whichever route is approved must validate A at trust-store admission; preserve strict signature equation/canonical R/S rules; produce pinned managed/native/JS binaries, source/API review and per-vector expected/.NET/JS decisions. A disagreement fails acceptance.
C1-C4 are incorporated in the contract/provenance alongside this gate report. M2/#141 and MPC_ACCEPTED remain unchanged; preview/post/NC/download/dispatch integration is absent.

## Sources
- https://nsec.rocks/docs/api/nsec.cryptography.publickey
- https://github.com/ektrah/nsec/blob/26.4.0/src/Cryptography/PublicKey.cs
- https://github.com/ektrah/nsec/blob/26.4.0/src/Cryptography/Ed25519.cs
- https://github.com/ektrah/nsec/blob/26.4.0/src/Cryptography/Formatting/PublicKeyFormatter.cs
- https://github.com/ektrah/nsec/blob/26.4.0/src/Cryptography/Formatting/Ed25519PublicKeyFormatter.cs
- https://doc.libsodium.org/advanced/point-arithmetic
