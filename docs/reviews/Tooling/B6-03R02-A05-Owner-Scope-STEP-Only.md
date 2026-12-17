# OD02-R00 — STEP-only current product scope
Date: 2026-12-17 Europe/Istanbul. DOCS ONLY.
Start b53b4c50a6ca4b0057d3b4dda4c56f9d98aa70cd; main 3dc27076e226f02edf8e44ffab9de879bd965d2e.
Owner clarification: "step bizim temel formatımız şu an farklı bir cad formatına girmeye ihtiyacımız yok".
Decision: STEP is the sole source format in current B6/product development scope. No IGES, STL, native CAD or other reader/adapter implementation, licensing, conversion pipeline, or real second-format conformance test is authorized or required for this scope.
FMT-01 in OD01 remains a long-term architectural constraint, not a multi-format delivery requirement. Preserve canonical boundaries and keep format-specific parsing/validation outside neutral core/runtime as appropriate; do not introduce speculative abstraction or refactor beyond demonstrated current needs. Existing authentic STEP session, C1/A1, provenance, diagnostics and coverage rules remain unchanged. No downgrade or silent fallback for unsupported input.
VM-FMT-01/02/04 remain proposed scoped architecture/STEP/unsupported-input checks; VM-FMT-03 may use only a minimal test-only neutral fixture if needed to verify boundary, not another format parser; VM-FMT-05 explicitly DEFERRED outside B6, not a closure blocker. No claim of multi-format support. Future format expansion requires separate owner scope decision.
C1–C4 owner direction supported conditional on neutral core; specific feasibility and independent Senior review still pending. No source/test/workflow/main changes, no CI/build/physical test. M2/production NO-GO; #147 DO NOT MERGE.
Next A06 consolidation: include OD01/OD02 and keep current acceptance based on STEP only.
