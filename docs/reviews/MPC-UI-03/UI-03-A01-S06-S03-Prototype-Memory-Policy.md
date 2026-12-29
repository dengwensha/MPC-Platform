# MPC-UI-03-A01-S06-S03 — Prototype memory policy

Owner decision: accepted 512 MiB resident peak acceptance threshold and 512 MiB job committed-memory hard cap, independently; single worker, no numeric GC cap, no uncontrolled fallback. Prototype only.

Start candidate: 46c3d83c70e2ba8e106ff2b5e0d05ee169447f17. Previous resource CI: 50740081611 (nine measurements). Peak observed prism resident/commit: 30.55/10.71 MiB; dense sphere: 121.92/105.03 MiB. These are historical observations, not new candidate results.

The isolated probe configures the fresh B6 job before starting the worker, preserves kill-on-close, verifies exact flags and limit by readback before launch/resume and after terminal proof. B6 source and qualification pins remain unchanged. No working-set hard cap is claimed: resident peak is checked independently before acceptance of a result. Missing or invalid observation, limit mismatch, or excess peak fails acceptance. The synthetic lifecycle harness remains unchanged in policy scope.

CI acceptance: nine actual capped measurements (three prism, three sphere, three other cases), nine policy boundary checks (two positive, seven negative) and existing qualification/regression gates. CI pending for this candidate; no new physical GPU evidence.

Open: actual allocation-denial behavior and classified failure/no-publication tests in the next step. A successful install/readback is not evidence that every refused allocation is detected. DR2-N05 and product gates remain open. No native tessellator, production integration, package, or main/foundation mutation authorized.
