# P3-R A04 — Cooperative recovery protocol (experiment)
- BUSY: the named mutex is owned. Do not inspect or force release the job.
- RECOVERY_PENDING_ACTIVE: old named job exists and has active members. Reject admission.
- RECOVERY_PENDING_EMPTY: old named job exists even though active count is zero. Reject admission; never reuse it.
- RECHECK_REQUIRED: old job name is absent at inspection. This is advisory, not an admission token. TryAcquire independently checks under the named mutex and creates a fresh job.
- Access denied, unexpected query failure or uncertain cleanup: no admission; preserve quarantine. No automatic retries, arbitrary PID termination, forced foreign-handle closure or fallback.
- An operator may close the legitimate owning application or observer through its normal lifecycle. If the old job persists, escalate to authorized support; no forced unlock. Product UX and operational policy require separate review.
Scope: same Windows session, cooperative clients, synthetic named job. Test-controller release of synthetic children is not a production recovery action. ACL/cross-session identity, app-domain boundaries and physical Windows 10 remain unverified. No memory-limit policy change.
