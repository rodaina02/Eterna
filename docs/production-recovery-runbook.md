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

### Stage 7.3C certificate custody gate

Before creating the first persistent key on the managed Eterna database, the operator must establish and **verify** recoverable custody of the matching private certificate. The application accepts `DataProtection__CertificateBase64` (the Base64 PFX) and `DataProtection__CertificatePassword`; it does not load a PFX path directly. Use a valid RSA private-key PFX (at least 2048 bits), with a distinct strong PFX password.

1. Choose an existing secure vault or protected backup arrangement that can recover a private file **and** its separate password after loss of this Windows machine. Record the primary custodian and an authorized recovery custodian privately. Do not place either secret in this runbook, Git, tickets, terminal transcripts, or application logs. If no such arrangement exists, stop before generating a certificate or starting Production against an empty key store.
2. Keep the working PFX outside the repository in a dedicated operator-owned directory. Disable inherited access and allow only the operator account and required system/backup principals; verify the resulting Windows ACL for the directory and file. A restricted local ACL is an access control, **not** a recoverable backup. Do not import the private key into a shared Windows certificate store for this procedure; the application loads the PKCS#12 bytes with an ephemeral process key set.
3. Store a protected, off-device copy of the PFX and a separate password record with independently recoverable access. An existing password manager with secure file storage and recovery can hold the two as separate records; otherwise use a protected removable or off-device file backup plus a separate recoverable password record. Verify that the backup can be retrieved and that the PFX opens with its password on an authorized recovery device or isolated operator session **before** database key initialization. Record only certificate thumbprint, location class, custody owners, backup date, and recovery-check outcome in the operational record.
4. At each restart, supply the same Base64 PFX and password through protected process configuration. For future MonsterASP hosting, verify the site's per-website secret access and IIS process behavior before placing them there; do not assume the local ACL transfers to the host. Retain each previous PFX and password as separate recovery records until no persisted key requires that certificate, and configure `DataProtection__PreviousCertificates__0__*` during rotation. Never remove a previous private key merely because its certificate expired.

The operator reported that no suitable custody or backup is currently available. This gate is **not accepted**; no certificate or managed key was created in the focused Stage 7.3C continuation.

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

For the dedicated Eterna project `jgokcyoeesthmvqvroqr`, the 18 December 2026 read-only dashboard check explicitly showed **Free Plan does not include project backups**. The project currently has no Eterna roles, schemas or application records. SQL 01, each EF migration script, SQL 02 and SQL 03 have separate commit boundaries. If provisioning stops after a committed step, compare the captured catalog snapshot and both migration histories, identify the failed transaction, and seek a reviewed forward correction; do not assume a full-batch rollback or blindly rerun uncertain SQL. Destructive project recreation or restore needs separate approval. Locally installed `pg_dump` 16.6 cannot dump the PG17.12 server; installed 18.3 can read it but its output is not guaranteed to load into PG17. Arrange a tested PG17-compatible logical export and isolated restore before non-synthetic data or persistent Data Protection keys are accepted. Preserve the matching PFX/password outside the database backup.

**Provisioning checkpoint, 18 December 2026:** Data API disablement and SQL 01 have committed; two Eterna roles and the migrator-owned empty `data_protection` schema exist. Passwords, both EF migrations and SQL 02/03 have not run. If continuation fails, inspect the current roles, ACLs, schema owner and both migration histories before any reviewed forward correction. No Eterna application record or key-ring row was inserted by this checkpoint. See the [Stage 7.3B execution record](stage-7-3b-supabase-provisioning-report.md#18-december-2026--authorized-execution-through-the-migration-hold-point).

**Later Stage 7.3B checkpoint, 18–19 December 2026:** Both reviewed EF migration sets and SQL 02/03 subsequently committed as `eterna_migrator`; the role credentials were set through protected operator prompts. The first attempt stopped *after* the application migration committed because of an operator-helper quoted-identifier check, and the remaining sequence was resumed from a verified catalog state without rerunning that migration. Both histories now contain their expected initial IDs; all Eterna tables and the key identity sequence are migrator-owned, and no client/contact/key rows exist. The [completion record](stage-7-3b-supabase-provisioning-report.md#18-december-2026--remote-provisioning-continuation-and-acceptance) contains the precise hashes and security checks. These independently committed boundaries cannot be undone by assuming one transaction. Before any non-synthetic data, establish a PG17-compatible encrypted logical export and isolated restore plus independent retention of the matching PFX and role credentials; the Supabase Free project has no provider backup.

**Stage 7.3C read-only checkpoint, 19 December 2026:** Stage 7.3B is formally closed. The [managed database acceptance report](stage-7-3c-managed-database-acceptance-report.md) defines a matching-PG17 encrypted Eterna logical export, off-site retention, independent PFX/credential custody, and restoration into a new isolated PG17 target. No export or restore was performed; do not accept non-synthetic data or persistent key material until the procedure is approved and actually rehearsed. A connector-side TLS observation does not establish application-side TLS or Supavisor recovery behavior.

**Stage 7.3C controlled execution, 19 December 2026:** Synthetic runtime permission and bounded Npgsql Session-pooler checks passed; all three application tables remain empty. Persistent encrypted Data Protection initialization was held because the operator has no durable secure PFX/password storage ready. Installed local clients are PG16 and PG18 only, with no isolated PG17 restore target; no export or restore rehearsal occurred. Set up independent encrypted certificate custody and a tested PG17-compatible export/isolated restore before any non-synthetic data. Keep the key table empty until the matching private key can be retained and recovered. See the [managed database report](stage-7-3c-managed-database-acceptance-report.md#19-december-2026--authorized-controlled-execution).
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
