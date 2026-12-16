# Eterna Production Recovery & Incident Runbook

Operational procedures for transient database outages, Data Protection key-ring failures, certificate rotation, and backup/recovery. The primary application-host target is MonsterASP IIS; Supabase PostgreSQL remains preferred, subject to validation. These procedures are not evidence that either provider has been provisioned or tested.

MonsterASP Free is evaluation-only under current provider terms, has no backup/SLA commitment, no AlwaysRunning, and an idle app pool. Do not process production contact data or rely on Free for production recovery. Premium or another production service requires separate approval. Revalidate provider terms and limits before use.

---

## 1. Transient Database Outage

### Expected Behavior
- **`GET /health/live`** remains HTTP `200 OK` (`{"status":"healthy"}`) — never touches PostgreSQL or Data Protection.
- **`GET /health/ready`** returns HTTP `503 Service Unavailable`:
  - `checks.database = "unhealthy"` while PostgreSQL is unreachable.
  - `checks.dataProtection = "database_unavailable"` if startup warm-up or periodic maintenance encountered the outage.
- **No ephemeral fallback** and **no automatic key generation** occur during an outage.

### Controlled Recovery
- Once PostgreSQL becomes reachable again, `GET /health/ready` triggers a single serialized `TryRecoverAsync` attempt (throttled by `DataProtection:RecoveryRetryInterval`, default `30s`; concurrent probes receive `503` without queuing duplicate warm-ups).
- When warm-up succeeds, `/health/ready` transitions automatically back to HTTP `200 OK`.

### When NOT to Restart vs. When to Restart
- **Do NOT recycle** the IIS application pool solely for a transient Supabase outage: restarting loses in-flight readiness recovery and adds connection pressure while PostgreSQL is recovering.
- **Restart** only if:
  1. Configuration or secrets were updated (e.g., rotated `eterna_app` password or updated certificates).
  2. `checks.dataProtection = "maintenance_failed"` persists across a scheduled maintenance interval (indicating a fatal timer/loop error that cannot self-heal without restart or explicit validation).
  3. The IIS-hosted application fails `/health/live` and a controlled app-pool recycle is justified.

### Recovery Verification Checklist
1. `GET /health/ready` returns HTTP `200` on every replica (`database: "healthy"`, `dataProtection: "healthy"`).
2. IIS/provider event logs and ASP.NET Core stdout show no recurring connectivity or warm-up errors; redact secrets and contact payloads before retaining logs.
3. Test `GET /contact` (Antiforgery token issuance) and confirm normal response.

---

## 2. Data Protection Corruption (`UndecryptableKeyRing`) & `MaintenanceFailed`

### `UndecryptableKeyRing` Behavior
- If existing rows in `data_protection."DataProtectionKeys"` contain malformed XML, unrecognized elements, duplicate key IDs, or keys that cannot be decrypted by the configured primary/previous RSA certificates:
  - At startup, `Eterna.Web` **fails fast** and refuses to start.
  - If encountered during runtime maintenance/recovery, status transitions to `UndecryptableKeyRing` and `GET /health/ready` returns HTTP `503` (`checks.dataProtection = "undecryptable_key_ring"`).
- **Automatic key replacement is deliberately prohibited:** Replacing unreadable keys automatically would mask certificate misconfiguration or database tampering and invalidate protected cookies/Antiforgery tokens across replicas.

### Safe Investigation and Restoration Steps
1. **Check recent secret changes first:** Verify `DataProtection__CertificateBase64` and `DataProtection__CertificatePassword` were not corrupted, truncated, or rotated without adding the prior certificate to `DataProtection__PreviousCertificates__0__*`.
2. **Inspect logs (sanitized):** Confirm whether the failure is certificate decryption (`CryptographicException`), malformed XML (`XmlException`), or unrecognized rows.
3. **Inspect `data_protection."DataProtectionKeys"` read-only (as authorized operator):**
   ```sql
   SELECT "Id", "FriendlyName", length("Xml") AS xml_length
   FROM data_protection."DataProtectionKeys"
   ORDER BY "Id";
   ```
4. **Restore missing decryption certificate** in `DataProtection__PreviousCertificates__0__*` if the primary certificate was rotated prematurely, then restart cleanly.
5. **What must NEVER be done casually:**
   - **Never** `TRUNCATE` or `DELETE` rows from `data_protection."DataProtectionKeys"` without first ruling out a missing certificate and confirming a backup exists.
   - **Never** switch to an ephemeral fallback or manually insert unencrypted XML keys.
   - If key material is genuinely irrecoverable (e.g., lost private key with no backup), follow an authorized break-glass procedure: back up existing rows, confirm impact (existing Antiforgery/TempData cookies will be invalidated), clear corrupted rows only under explicit operator approval, and let warm-up initialize a fresh encrypted key ring.

### `MaintenanceFailed` Behavior
- Indicates an unexpected non-DB, non-corruption exception during periodic maintenance (`GET /health/ready` returns HTTP `503`, `checks.dataProtection = "maintenance_failed"`).
- A healthy PostgreSQL ping alone cannot clear `MaintenanceFailed`.
- Inspect sanitized IIS/provider event logs and ASP.NET Core stdout for the logged exception type. If it was a single-tick anomaly, the next scheduled maintenance tick can validate the key ring and restore `200 OK`; if the maintenance loop terminated fatally, inspect configuration and perform a controlled restart of the named site/app pool.

---

## 3. Data Protection Certificate Rotation

Because `DataProtectionKeyContext` encrypts persisted XML keys using `DataProtection:CertificateBase64` and decrypts using both primary and `PreviousCertificates`:

1. **Generate a new RSA `>= 2048`-bit PKCS#12 (`.pfx`) certificate** in your secure key-management workflow (never commit `.pfx` files or Base64 strings to Git).
2. **Stage the overlap configuration (zero downtime):**
   - Move the current primary certificate/password into `DataProtection__PreviousCertificates__0__CertificateBase64` and `DataProtection__PreviousCertificates__0__CertificatePassword`.
   - Set the new certificate/password in `DataProtection__CertificateBase64` and `DataProtection__CertificatePassword`.
3. **Roll out the configuration** across all replicas and verify `GET /health/ready` returns HTTP `200`.
   - Existing keys encrypted under the old certificate continue decrypting seamlessly via `PreviousCertificates`.
   - New keys created during proactive rotation (90-day lifetime / 14-day rotation lead time) are encrypted with the new primary certificate.
4. **Safe overlap period:** Retain the previous certificate in `PreviousCertificates` until **all** persisted keys encrypted under it have expired and are no longer needed (at minimum beyond the 90-day key lifetime + any operational margin, or until an audited key-ring lifecycle cleanup is performed). Note that Stage 3's fail-closed validator verifies *every* persisted key row in `data_protection."DataProtectionKeys"` is decryptable — **never** remove a previous certificate while any row encrypted with that certificate still exists in `data_protection."DataProtectionKeys"`, or startup/maintenance will report `UndecryptableKeyRing`!
5. **Validation before removing a previous certificate:** Confirm no remaining row in `data_protection."DataProtectionKeys"` depends on the retiring certificate before removing it from `PreviousCertificates`.

---

## 4. Backup and Recovery

### Supabase Backup Capabilities (Revalidate Before Any Data Use)
- Current Supabase documentation says Free projects have no automated backups and may pause after a week of low activity; daily automatic backups are a paid-plan capability. Verify the active plan in Dashboard → **Database → Backups** before any data is accepted. On Free, create off-site logical exports and rehearse restore; do not imply a backup exists just because a project is active.
- For paid plans, verify retention and any PITR add-on directly. An advertised daily schedule implies an RPO up to the schedule interval unless a tested supplemental backup or PITR policy provides a shorter RPO.

### MonsterASP Hosting and PostgreSQL
- Current MonsterASP Free terms prohibit production workloads and production processing of personal data; Free is not a production recovery target. Free data is not provider-backed-up and may be suspended/deleted. The PostgreSQL product describes user-initiated dump/restore; export dumps off-site and test restore instead of treating this as a provider backup commitment. Do not rely on Free for Eterna lead data.
- MonsterASP PostgreSQL is not the selected database provider. If separately evaluated, document its actual PG18/PgBouncer transaction-mode limits, backup availability for the chosen plan, download/restore test, 100-connection cap, TLS and role privileges. Do not equate a provider `pg_dump` page with a verified off-site backup.
- The IIS app pool can idle-stop after three hours on MonsterASP. A later request restarts the process; persisted encrypted DB keys and certificate configuration must survive this restart. The hosted maintenance timer pauses while the process is stopped. Verify `/health/ready` after cold start before accepting allowed traffic.

### Data Protection Key & Certificate Co-Preservation
- Restoring `data_protection."DataProtectionKeys"` from a backup is **only useful if the matching PFX decryption certificate(s) and password(s) are preserved** in an independent secret manager / vault.
- Store encrypted backups of all active and previous Data Protection `.pfx` certificates in a secure secrets vault separate from the database.

### Post-Restore Verification
After any database restore:
1. Verify `public."__EFMigrationsHistory"` and `data_protection."__EFMigrationsHistory"` match the deployed application version.
2. Verify both Eterna roles have no outgoing memberships and no effective database `CREATE`; direct `TEMPORARY` grants must be absent. Effective `TEMPORARY` inherited through `PUBLIC` is permitted and PUBLIC database ACLs must remain unchanged.
3. Verify `eterna_migrator` global and schema-specific table/sequence default ACLs remain restrictive. If they need correction, run `01-roles-and-schemas.sql` as an authorized provisioning administrator before any further migration; then re-run `02-application-permissions.sql` and `03-data-protection-permissions.sql` to restore/verify explicit object grants.
4. Verify ownership, table/sequence grants, and migration-history isolation. If a restore or later migration created objects under an unexpected owner or explicit broad grants, stop and resolve those ACLs before deployment.
5. Verify `GET /health/ready` returns HTTP `200` before routing any separately authorized traffic. For IIS, inspect provider event/stdout logs and recycle only the named site/app pool as needed; do not assume a container deployment.
