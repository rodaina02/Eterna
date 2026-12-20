# Phase 7.2 — Stage 4: Health, Readiness & Data Protection Recovery

## 1. Liveness vs. Readiness

| Endpoint | Purpose | Dependencies Checked | Rate Limiting | Response Codes |
|---|---|---|---|---|
| `GET /health/live` | Process liveness | None (never queries PostgreSQL or Data Protection) | Disabled | `200 OK` |
| `GET /health` | Backward-compatible liveness alias | None (identical to `/health/live`) | Disabled | `200 OK` |
| `GET /health/ready` | Traffic readiness | Bounded PostgreSQL connectivity (`SELECT 1`, 3s timeout) + Data Protection key-store health | Disabled | `200 OK` / `503 Service Unavailable` |

- **Liveness** confirms only that the ASP.NET Core process is running and serving HTTP. It stays `200 OK` during transient database outages so orchestrators do not crash-loop healthy containers.
- **Readiness** confirms that the instance can safely serve production traffic: PostgreSQL is reachable **and** the Data Protection key ring is initialized, decryptable, and healthy. A successful database ping alone is never treated as proof of Data Protection health.

## 2. Response Formats

All health endpoints return minimal, sanitized JSON without exception messages, stack traces, connection strings, or secret material.

### Liveness (`200 OK`)
```json
{
  "status": "healthy"
}
```

### Readiness (`200 OK` or `503 Service Unavailable`)
```json
{
  "status": "ready",
  "checks": {
    "database": "healthy",
    "dataProtection": "healthy"
  }
}
```

Possible `checks.dataProtection` values:
- `healthy` — Key ring is initialized and verified decryptable (or Development ephemeral mode).
- `initializing` — Required startup warm-up or recovery has not yet completed.
- `database_unavailable` — Key store could not be read due to a database connectivity failure.
- `undecryptable_key_ring` — Persisted key material is malformed, unknown, or cannot be decrypted with the configured certificate(s).
- `maintenance_failed` — Periodic background maintenance encountered an unexpected failure; readiness remains `503` until an explicit safe validation succeeds.

## 3. Configuration Defaults (`DataProtection` section)

| Setting | Default | Allowed Range | Purpose |
|---|---|---|---|
| `DataProtection:RecoveryRetryInterval` | `00:00:30` (30 seconds) | `> 0` and `<= 5 minutes` | Minimum cooldown between controlled recovery attempts while status is `DatabaseUnavailable`. |
| `DataProtection:MaintenanceInterval` | `12:00:00` (12 hours) | `> 0` and `<= 7 days` | Interval between periodic Data Protection maintenance warm-ups on long-running instances (comfortably within the 14-day proactive rotation boundary). |

Values outside these bounds fail fast during application startup.

## 4. Transient Database Outage & Controlled Recovery

- In Staging and Production, if PostgreSQL is unreachable at startup, `DataProtectionKeyStoreWarmupHostedService` logs a sanitized error and leaves status as `DatabaseUnavailable`.
- Automatic key generation remains disabled (`.DisableAutomaticKeyGeneration()`) and **no ephemeral fallback** is used.
- While unavailable, `/health/live` returns `200` and `/health/ready` returns `503`.
- When PostgreSQL becomes reachable again and `/health/ready` runs:
  1. Only a single recovery attempt may run in flight per application instance (serialized via the shared `SemaphoreSlim` gate in `DataProtectionKeyStoreWarmup`).
  2. Concurrent readiness requests reuse the current status (`503`) rather than starting duplicate warm-ups.
  3. Recovery attempts are throttled by `RecoveryRetryInterval` (default 30s) to prevent tight retry loops against a recovering database.
  4. Once warm-up succeeds, status transitions to healthy (`InitializedEmptyStore` or `HealthyExistingKeyRing`), `/health/ready` returns `200 OK`, and subsequent readiness probes do not re-run warm-up.

## 5. Periodic Maintenance & Key Rotation

Because automatic background key generation is disabled, `DataProtectionKeyStoreWarmupHostedService` runs a `PeriodicTimer` loop every `MaintenanceInterval` (default 12 hours) using the **same** serialization gate as startup warm-up and readiness recovery:

- Preserves the 90-day key lifetime and 14-day proactive rotation lead time on long-running containers.
- Does not generate keys unnecessarily when an active key has more than 14 days remaining.
- Never overlaps with an in-flight recovery attempt.
- A single shutdown task coordinates host stop, asynchronous disposal and synchronous disposal. Each stop token bounds only that caller's wait. The service waits for cancellation callbacks and the maintenance task before disposing the maintenance token source. Disposal joins the same work even if a stop deadline elapsed. A synchronous key-store read may still need to finish.
- The loop owns its timer. Dependency injection owns the warm-up gate through its singleton and disposes the certificate bundle. Readiness recovery follows the request token. See the [Stage 6C lifecycle evidence](stage-6c-lifecycle-and-final-integration-report.md).
- If a maintenance check detects a database outage or key-ring corruption, the shared status updates immediately and `/health/ready` transitions to `503`.

## 6. Corrupted / Undecryptable Key Rings & Why There Is No Ephemeral Fallback

- If existing key-store rows are malformed, contain unrecognized XML elements, or cannot be decrypted with the configured primary/previous RSA certificates, status becomes `UndecryptableKeyRing` and `/health/ready` returns `503`.
- Recovery and periodic maintenance **never** attempt to auto-repair `UndecryptableKeyRing` by generating replacement keys.
- **No ephemeral fallback:** Silently falling back to ephemeral in-memory keys in Production/Staging would break Antiforgery tokens and protected cookies across replicas and restarts, masking a serious configuration or data-integrity incident.
- **Operational expectation:** `UndecryptableKeyRing` requires operator investigation (verifying `DataProtection:CertificateBase64`, `DataProtection:PreviousCertificates`, and the contents of `data_protection."DataProtectionKeys"`) rather than automatic key replacement.
