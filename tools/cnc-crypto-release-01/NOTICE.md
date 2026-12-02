# Test data attribution
Wycheproof EDDSA vectors: C2SP/wycheproof, Apache-2.0.
https://github.com/C2SP/wycheproof
Taming the many EdDSAs cases: Kostas Chalkias, François Garillot, Valeria Nikolaenko; novifinancial/ed25519-speccheck, Apache-2.0.
https://github.com/novifinancial/ed25519-speccheck/tree/65519336fda78a3d016e947df6d82848aca0c9da
RFC8032 section 7.1 test1: RFC Editor/IETF, https://www.rfc-editor.org/rfc/rfc8032.html .
Vectors are normalized from upstream JSON, not new cryptographic constructions. Explicit boundary fixtures mutate encoding/scalar/length fields; Q+(0,-1) uses noble Point.add to generate a public test key. No private key/signing is used.
Wycheproof acceptable cases are rejected by this experimental application policy; that is not a claim that every Ed25519 standard requires rejection. Taming 0-5/8-11 are rejected by public-key admission, 6-7 by S range.
Source URLs and exact artifact hashes are in dependencies.lock.json. See included Apache-2.0 license for upstream vector terms.
