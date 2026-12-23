# MPC-UI-02-A04-S01 — Mesh provenance contract [HARDEN]

Start: fde0105b28a51d1c21f594c61d79a7a952d4e3b3 (PV02-CL01 merge). DR5-N02: mesh geometry buffers lack explicit producer identity/version and surface deviation/normal policy. This step adds immutable, backend-neutral declarations only. No backend, renderer policy, admission, dependency, Core or Worker changes.

- Separate metadata schema v1; existing geometry FormatVersion and ordered mesh content fingerprint remain unchanged. Source hash/face linkage stay with StepMeshPreview. Metadata declarations are not geometric proof and do not authorize admission.
- Stable bounded producer ID/version, explicit flat/smooth normal policy, planar-not-applicable (not zero geometric error) or positive finite maximum chordal deviation in mm. No implicit tolerance.
- Explicit tagged overloads for ordinary and dense snapshots require millimetres and a complete normal buffer. Legacy overloads remain unchanged and untagged (null); no automatic promotion. Existing size checks and owned immutable buffers remain unchanged. Renderer enforcement and producer population are later steps S02/S03; DR5-N02 remains open.
- Contract tests: previous 23 plus 12 focused cases, exact 35/35, missing-case control expected=35 actual=34. Contract harness compares exact ArgumentException diagnostics (including the runtime-formatted parameter suffix); existing geometry tests/fixtures unchanged. No external packages.
- Validation: release build, exact-count/negative control, dependency isolation, Renderer Probe and full regression/corpus CI required. No local .NET SDK in this development workspace; CI provides execution evidence. No main merge.

Next: S02 bind producer identity and actual documented tolerance at the canonical service boundary; S03 enforce declared normal policy, then S04 review and regression. General user admission and external backend remain excluded.
