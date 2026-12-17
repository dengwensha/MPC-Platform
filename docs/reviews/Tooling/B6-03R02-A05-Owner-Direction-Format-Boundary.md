# B6-03R02-A05 — Owner direction and format-independent core boundary (OD01-R00)
Date: 2026-12-17 Europe/Istanbul. DOCS ONLY.
Start 0e89cd3e2f2771b9ad00966fd5671f19592ee87d; main 3dc27076e226f02edf8e44ffab9de879bd965d2e.

## Owner direction
Owner statement: "mimari önerileri destekliyorum eğer bu mimari çekirdeği format bağımsız bir hale getirecekse bunu mutlaka yapmalıyız".
Recorded as support for C1–C4 architectural direction conditional on achieving a format-independent core. This is not blanket approval of unresolved numerical limits, implementation choices, feasibility or product acceptance. Independent Senior review remains required. D01–D04 historical scope unchanged.

## Verified current boundary
At pinned main:
- src/MPC.Worker/WorkerRequestProcessor.cs blob de5521c0e03d7548d29e12bd14dc70a39c203967 directly uses StepImportApplicationService and StepImportRequest.
- src/MPC.Application/Step/StepImportApplicationService.cs blob 3a5ba8c4a829a924e0e9ea3b93a795725c7e3c44 constructs STEP reader/semantic mapper and canonical topology assembler; existing single MANIFOLD_SOLID_BREP root restriction.
- src/MPC.Application/Inventory/InventoryEvidence.cs blob aa4d7ab6bc387bfa9db6b9473558bc822a081f06 is STEP-specific, with authentic same-capture session ownership, private captured bytes and STEP inventory.
- src/MPC.Connectors.Step/StepConnector.cs blob 560b6c05cf9109b9dbd6e58b72fe0a9b560f2361 projects CadModelSnapshot from STEP header, inventory and units; its separate path reads are not evidence of same-capture integrity.
- src/MPC.Application/MPC.Application.csproj blob 29722111b72ab64245d66f599727d6a081851afd directly references STEP connector and mapper alongside canonical Geometry/Topology and generic connector/mapping projects.
Current architecture has canonical layers, but end-to-end format independence is NOT established. Runtime separation addresses CAD/process independence, not format independence by itself.

## Proposed additional cross-cutting architecture requirement FMT-01
Keep source-format parsing, raw entity identities, format-specific schema/units/coverage and provenance checks in adapter/source-specific application boundary. Define neutral canonical geometry/topology and explicit capability/coverage evidence at the consumption boundary. Common guarded capture orchestration and resource supervision must not depend on STEP parser types or extension-specific policy. Domain eligibility must preserve format-specific authentic evidence and require capability appropriate to requested evaluator; no synthetic B-Rep equivalence for mesh inputs, no invented topology, no unsupported format fallback or approval. Neutral DTOs and adapter metadata alone cannot mint authentic proof. Preserve existing same-session C1/A1, revision, severity, ordering and source provenance requirements for STEP. Existing STEP remains first implemented/reference adapter; IGES/STL/native CAD are future candidates, not commitments or implemented support. No generic abstraction may weaken existing STEP validation.

## Scope control and decision dependencies
C1–C4 drafts remain proposed; owner supports direction as above. FMT-01 is new proposed requirement derived from owner direction, not a recovered historical ADR. Do not expand B6 into multi-format implementation. Before product implementation, define minimal adapter boundary, canonical capabilities, trust/issuance path and dependency rules; independent review must distinguish existing STEP-specific Application orchestration from target generic core. Evaluate whether separate application submodule is needed only after source/dependency audit; no new project approved. Runtime candidate remains external to Worker; no format-specific parsing in supervisor. Separate later roadmap item for second adapter validation. No automatic migration, no new dependencies or format implementation here.

## Proposed verification additions (NOT RUN)
VM-FMT-01 static/effective dependency rules: neutral core and runtime orchestration do not import STEP/other adapter types; adapter-specific boundary permitted; verify exact namespace/project boundary before implementation.
VM-FMT-02 existing STEP semantic, provenance, C1/A1 and diagnostic parity at future exact SHA.
VM-FMT-03 test-only alternate neutral input/adapter fixture verifies dispatch and capability rejection without granting production proof issuance; does not establish real alternate format support.
VM-FMT-04 unsupported/mismatched format or insufficient geometry capability (e.g. mesh vs exact B-Rep) fails closed for requested evaluator; no silent conversion or fallback.
VM-FMT-05 independent real second-format adapter conformance and supported evaluator parity where meaningful, deferred to separate product scope; NOT prerequisite to B6 documentation closure, required before claiming multi-format product support.
No tests implemented/run. Include in consolidated matrix with deferred scope clearly marked.

## Disposition
Owner architectural direction recorded. Specific decisions and feasibility remain pending. C1–C4 not CLOSED; F01–F07 and T3 tracked; T6 source gap unresolved. Main and #147 unchanged; no local intervention, CI/build or physical test. M2/production NO-GO. Next: consolidated ADR register and verification/gate/risk reconciliation, including FMT-01 and independent Senior review question on format boundary.
