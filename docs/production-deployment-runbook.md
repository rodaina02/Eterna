# Eterna Production Deployment Runbook

This runbook preserves the approved manual PostgreSQL migration process and records the revised hosting architecture. The primary application target is MonsterASP.NET IIS; Supabase remains the preferred PostgreSQL provider, conditional on live compatibility, plan, backup, and connectivity validation. Docker remains an optional portability target and is not supported as a MonsterASP deployment method.

> **Never** commit credentials, connection strings, private keys, or PFX certificates to Git. This runbook is planning guidance until each provider and deployment stage is separately authorized and validated.

## 1. Provider gates and project selection

- **MonsterASP Free:** authorized as an initial evaluation target on a temporary subdomain, with no paid purchase. Current provider terms restrict Free to development/testing/learning/evaluation and explicitly prohibit commercial purposes, production workloads, and production processing of personal data. Eterna's current website promotes a company and collects contact inquiries; do not publish/promote that site or accept real submissions on Free unless MonsterASP confirms in writing that the specific use is permitted. The current Privacy page is still placeholder copy. The contact service persists a submission **before** attempting notification; if Resend is absent/fails, the form returns an error but the row remains stored. Therefore an absent API key is not a safe way to prevent personal-data collection. A real public preview needs a reviewed privacy notice and an approved server-side way to disable submissions (or another approved plan/use). No such application change or purchase is authorized here.
- The provider terms describe its Data Processing Agreement as accepted when ordering or renewing a paid service. Do not assume Free includes a DPA or is suitable for personal-data processing; obtain provider/legal clarification before any personal data is handled.
- Free is not production-ready: provider terms state no SLA/support commitment and that Free data is not backed up by MonsterASP; automated daily backups are absent. The PostgreSQL product describes operator-initiated dump/restore, which is not an off-site backup until exported and restore-tested. Free also has no email service, limited traffic, 256 MB RAM, 5 GB website storage, one 1 GB database, HTTPS by support request, no AlwaysRunning, and possible inactivity deletion. A request to enable HTTPS is not evidence it is active. Do not rely on Free for availability, backup, email, or real lead processing.
- **MonsterASP Premium:** future official branded launch option only after separate approval/purchase. Provider pricing currently lists Premium Single at USD 23.40 billed annually for year one and USD 30/year renewal, with custom domains, 512 MB/site, 25 GB/site, daily backups, and HTTPS; AlwaysRunning is available only on request, not guaranteed by plan. Revalidate terms/prices and actual limits before any purchase.
- **Database:** use Supabase PostgreSQL as the initial preference because Stage 5 SQL is designed for Supabase PostgreSQL 16. Current Supabase Free has 500 MB, pauses after a week of inactivity, and has no automated backups; maintain and test separately stored logical backups. Do not treat Free as production-ready. MonsterASP PostgreSQL is only an alternative pending role authority, ACL/ownership, PgBouncer transaction pooling, TLS, backup/restore, EF migration, and Stage 5 security validation.
- Do not create provider resources or contact provider support through this runbook without separate authorization.

Official provider details below were checked 15 December 2026 and are mutable. Recheck [MonsterASP terms](https://www.monsterasp.net/Terms/), [Free plan](https://www.monsterasp.net/ASP.NET-Freehosting/), [pricing](https://www.monsterasp.net/Pricing/), [.NET 10 hosting](https://www.monsterasp.net/.NET10-Hosting/), [IIS support](https://help.monsterasp.net/getting-started/first-steps/supported-technologies), [PostgreSQL](https://www.monsterasp.net/PostgreSQL-Hosting/), and [Supabase plans](https://supabase.com/pricing) before use.

## 2. Supabase provisioning and database connectivity

1. Verify selected project region, active plan, database version, backup/export ability, inactivity pause policy, IPv4/IPv6 reachability from the selected MonsterASP data center, and TLS requirements.
2. **Runtime (`eterna_app`):** select a connection endpoint supported by MonsterASP's actual outbound network and validate TLS/Npgsql pooling. Supabase shared pooler session mode is IPv4 reachable on port 5432 and supports session features; direct connections are IPv6 on Free unless an IPv4 add-on is active. Use exact host/username from Supabase Connect UI. Do not assume availability from this source review.
3. **Migrations (`eterna_migrator`):** use a supported direct or session-mode connection; do not run DDL through transaction-mode pooling. Confirm authorized provisioning identity can execute the Stage 5 roles/membership/ownership/default-ACL operations in the target project.
4. **PostgREST hardening:** Eterna does not call Supabase Data API. Ensure `data_protection` is not in exposed schemas and remove `public` from exposed schemas if the project configuration permits and no other approved product relies on it. Confirm anon/authenticated exposure is disabled for Eterna tables; do not add permissive RLS policies.
5. **Provision/adopt:** follow `docs/stage-5-supabase-production-setup.md` and `database/production/README.md`. Fresh: execute SQL 01 as authorized Supabase provisioning role, set role passwords out-of-band, run reviewed EF SQL migrations as `eterna_migrator`, then SQL 02 and 03. Adoption: execute 01 and required pre-migration permissions against existing objects with the authorized owner/provisioner, run reviewed migrations as migrator, then refresh SQL 02/03.
6. SQL 01 must enforce default ACL hardening before any Eterna migrations. It temporarily grants database CREATE only when adopting the `data_protection` schema and revokes it in the same transaction. Table adoption uses schema CREATE, not database CREATE. See the Stage 5 scripts; do not duplicate or bypass these rules.
7. Keep database privileges as documented: direct CREATE and TEMPORARY grants are revoked from Eterna roles; effective database CREATE must be false. Effective TEMPORARY inherited through PUBLIC is permitted, and PUBLIC database ACLs are unchanged. SQL 01 intentionally runs `REVOKE CREATE ON SCHEMA public FROM PUBLIC`; this is a global `public`-schema change, not isolated to Eterna. Review the effect before execution.
8. Verify role attributes/outgoing membership rejection, authorized incoming provisioning membership, effective privileges, global/schema default ACLs, ownership, runtime object grants, migration history, and Data API isolation before application deployment or traffic.

Current Supabase Free offers no automatic backups. Export logical backups off-site and rehearse restoration before any non-synthetic data is accepted. Revalidate [connection modes](https://supabase.com/docs/guides/database/connecting-to-postgres), [pooler limits](https://supabase.com/docs/guides/database/connecting-to-postgres/pooling-and-limits), and [backup policy](https://supabase.com/docs/guides/platform/backups).

## 3. IIS publish artifact and settings

The current Web project targets `net10.0` and uses `Microsoft.NET.Sdk.Web`; it declares no runtime identifier or self-contained publish setting. The intended artifact is framework-dependent, Release, IIS-compatible. A Web SDK publish should generate `web.config`/ASP.NET Core Module metadata, but the current working tree has not been published for MonsterASP and no artifact has been verified. Inspect the real output before deployment; do not assume its generated hosting model or server compatibility.

Preferred command after a supported .NET 10 SDK is available and the source has been reviewed:

```text
dotnet publish src/Eterna.Web/Eterna.Web.csproj --configuration Release --framework net10.0 --self-contained false --output artifacts/monsterasp-preview
```

Use the provider's supported Web Deploy or manual FTP/SFTP method after verifying the target site, deployment profile, selected .NET version, IIS/ANCM hosting model and process bitness. Do not store a publish profile, password, temporary domain, provider path, or PFX in source. Prefer the generated web.config; make provider-specific changes only after inspecting it and obtaining authorization. MonsterASP documents InProcess as recommended and DLL-based OutOfProcess as supported; the actual installed runtime patch and selected settings remain unverified.

Configure application values using per-website environment variables/control-panel settings where available; provider help says ASP.NET Core maps double-underscore variables to nested settings, settings take effect after process restart, and values may be revealed in the panel. Limit access to authorized operators and never echo secrets in tickets/logs. `ASPNETCORE_ENVIRONMENT` must be `Production`, not `Development`.

| Variable | Secret? | Required | Notes |
|---|---:|---:|---|
| `ASPNETCORE_ENVIRONMENT` | No | Yes | `Production` for hosted acceptance and production. |
| `ConnectionStrings__DefaultConnection` | Yes | Yes | Only the least-privilege `eterna_app` login; remote PostgreSQL host, TLS required. |
| `Database__AutoInitializeInDevelopment` | No | Recommended | `false`; production code never auto-migrates or seeds. |
| `DataProtection__ApplicationName` | No | Yes | Stable value `Eterna.Web` across restarts/instances. |
| `DataProtection__CertificateBase64` | Yes | Yes | Base64 PKCS#12 with private RSA key >=2048 bits, valid for encryption. |
| `DataProtection__CertificatePassword` | Yes | If PFX protected | Keep distinct from database credentials. |
| `DataProtection__PreviousCertificates__0__CertificateBase64` | Yes | During rotation | Old certificate for decrypting persisted keys during overlap. |
| `DataProtection__PreviousCertificates__0__CertificatePassword` | Yes | If old PFX protected | Do not retire before old keys no longer require it. |
| `DataProtection__RecoveryRetryInterval` | No | Optional | Default `00:00:30`; bounded to <= 5 minutes. |
| `DataProtection__MaintenanceInterval` | No | Optional | Default `12:00:00`; <= 7 days. Free idle shutdown pauses this in-process loop. |
| `Contact__IpHashSecret` | Yes | Yes | Strong random HMAC secret. |
| `Resend__ApiKey` | Yes | Only if authorized email | Resend API key. Free hosting email service is absent; outbound HTTPS API permission is unverified. |
| `Site__CanonicalBaseUrl` | No | Yes | Actual approved HTTPS origin. Temporary-host canonical value is preview-only. |
| `ReverseProxy__ForwardLimit` | No | If proxy headers used | Set from observed IIS/provider topology, not assumed. |
| `ReverseProxy__KnownNetworks__0` / `ReverseProxy__KnownProxies__0` | No | If proxy headers used | Configure only actual trusted proxy addresses. Current source keeps loopback defaults otherwise. |

There is no container port/`ASPNETCORE_HTTP_PORTS` requirement for IIS. `Program.cs` enables forwarded-header middleware and disables HTTPS redirection outside Development while enabling HSTS; validate the actual IIS scheme and TLS termination. Never trust arbitrary forwarded headers. Verify secure cookies only after HTTPS is active.

## 4. Hosted preview gate and acceptance

No public MonsterASP preview is authorized by this runbook. If later separately authorized, verify current Free terms first. Do not expose a company promotional preview or accept real contact information unless the provider has confirmed the intended use is allowed or a separately authorized plan permits it. The existing contact form persists submissions before notification; missing Resend configuration returns an error but does not undo the stored personal data. The Privacy page is placeholder copy and no environment setting disables intake. A safe public test therefore requires separately authorized server-side submission-disable implementation/configuration and reviewed privacy content. Do not invite real visitors to submit synthetic data.

Before any application publish:

1. Confirm the approved disposable website/project, temporary hostname, Free-plan terms gate, environment and manual deployment method; use no unreviewed GitHub auto-deploy.
2. Confirm allowed HTTPS has actually been activated. The Free page currently says support-ticket request is required; Premium HTTPS is automatic. Test redirect/scheme, HSTS, secure cookies, forwarded headers, canonical links, sitemap/robots and temporary-host noindex behavior.
3. Set `Site__CanonicalBaseUrl` to the correct test origin. Current `/robots.txt` allows `/`; preview noindex is **not** implemented globally. Configure a verified provider response header/host policy or separately authorize a minimal application change before exposing a preview to indexing. Do not assume robots disallow is equivalent to `noindex`.
4. Load only synthetic database content and test contact data. Run no real Resend delivery. Verify outbound HTTPS to Resend separately; the provider's email-service exclusion does not establish external HTTPS blocking.
5. Verify `/health/live` returns 200; `/health/ready` returns 200 only when PostgreSQL and persistent Data Protection key store are healthy. Verify public pages/assets, contact validation/antiforgery and that no production credentials appear in package/logs.
6. Capture deployment artifact hash, .NET SDK/publish command, actual server runtime patch, IIS/ANCM hosting model/bitness, sanitized event/stdout logs, HTTPS/headers, health results, and test data cleanup evidence.

The Free site's 3-hour idle timeout stops the app; cold start runs hosted startup/warmup again. The 12-hour in-process Data Protection maintenance loop does not run while the site is stopped. This may be acceptable for an evaluation only if persisted key recovery, readiness and first-request behavior pass. Free has no AlwaysRunning. Premium AlwaysRunning is support-enabled on request and process recycling still occurs; assess before official launch.

## 5. Manual migration and deployment ordering

Production and Staging never auto-migrate or seed. Use the database procedure in Section 2 and Stage 5 canonical documentation.

### Pre-migration

1. Validate the exact database endpoint/plan/version/backup and role identity through a secure operator channel. Never put production credentials into the app site or logs.
2. Take an off-site logical backup and verify a restore path. For Supabase Free, there are no automatic backups; manual export is mandatory. For a future MonsterASP PostgreSQL selection, verify the provider backup/download/restore procedure and limits.
3. As the authorized provisioning identity, execute SQL 01; verify it completed atomically. For adoption, run SQL 02/03 against existing objects as owner/provisioner before new migrations where the Stage 5 scripts require it.
4. Generate and review SQL scripts for both EF contexts. Inspect explicit `GRANT`, `ALTER DEFAULT PRIVILEGES`, `SET ROLE`, ownership and unexpected object creators.
5. Ensure restrictive global and managed-schema defaults are enforced before migration. Execute reviewed scripts as `eterna_migrator`, never from the runtime site's credentials.

### Post-migration and release

1. Run `02-application-permissions.sql` and `03-data-protection-permissions.sql` after every migration that adds/changes managed objects.
2. Verify expected histories, object owners, direct/effective grants, sequences, restrictive default ACLs, role membership, no effective permanent database CREATE for Eterna roles, and Data API isolation.
3. Verify the runtime site contains only `eterna_app` connection settings and persistent certificate configuration. Confirm readiness is HTTP 200 before any approved traffic.
4. Deploy manually from the reviewed framework-dependent publish artifact. Keep a prior verified artifact and a recorded deployment timestamp. Do not enable automatic production deployment.
5. Verify HTTPS, canonical/noindex policy (preview), pages/assets, health, database operations, key persistence, sanitized logs and application-pool startup/recovery. Do not claim release acceptance from local publish alone.

### Rollback

- **Application rollback:** restore the prior reviewed publish artifact only if compatible with the migrated schema; verify readiness and contact/data protection behavior.
- **Schema caution:** do not blindly run destructive EF `Down()` migrations. Prefer a reviewed additive forward fix. Database restore requires explicit authorization and acceptance of data loss to the chosen recovery point.
- **ACL gate:** explicit grants in later migrations or objects created by unexpected owners bypass migrator defaults. Stop release until owners and ACLs are inspected and corrected through the approved SQL procedure.
- **Host failure:** capture sanitized IIS/provider event, ASP.NET Core stdout, access logs and status. For app-pool startup errors or memory recycling, check actual runtime/bitness, web.config, environment settings, RAM and provider logs; restart only the named test site or approved app pool.



Phase 7.3A preflight was completed on 17 December 2026. The [canonical preflight](stage-7-3-hosted-infrastructure-preflight.md) confirms MonsterASP Free is evaluation-only under current terms and identifies Premium Single as the lowest advertised eligible public-site tier, subject to purchase approval. Supabase remains the preferred database pending hosted compatibility. Phase 7.3B–D, purchases and deployment require separate authorization.

Phase 7.3A was formally closed by the user on 17 December 2026. Phase 7.3B has separate project-creation and remote-SQL approval gates. The connected Supabase Free organization currently lists two unrelated active projects; no Eterna project or available Free slot has been verified. See the [7.3B provisioning report](stage-7-3b-supabase-provisioning-report.md) before any remote work.
