# Phase 7.3A hosted infrastructure preflight

17 December 2026. Phase 7.2R is formally closed for local integration. **Recommendation:** use MonsterASP Premium Single as the lowest advertised eligible tier for a public Eterna company site, subject to a separately approved purchase. Use Supabase as the preferred database for the existing security scripts, subject to live authority, network and backup validation. Use Free hosting only for a controlled evaluation with synthetic data and access restrictions. No provider resources have been created.

## Provider facts and decision

| Requirement | MonsterASP | Supabase and decision |
|---|---|---|
| Eligibility | Free terms limit use to development, testing, learning and evaluation. They prohibit commercial use, production workloads and production personal-data processing. Free has no SLA, support commitment or provider backup. Eterna's public corporate/lead site needs an eligible paid tier. | Supabase Free is available for a synthetic database evaluation. It may pause after seven days of low activity and has no automatic backups. |
| Price and capacity | Free $0, 256 MB site RAM, 5 GB files, 1 GB database. Premium Single $1.95/month billed $23.40 first year, then $2.50/month billed $30 annually, excluding applicable VAT. Premium Single has 512 MB per site, 25 GB files, two 2 GB databases, HTTPS and daily backups. | Free $0 with 500 MB database and two active projects. Pro starts $25/month, includes 8 GB database and seven-day daily backups. |
| Runtime and access | Provider advertises .NET 10, IIS in-process/out-of-process, Visual Studio/Web Deploy, GitHub, FTP/SFTP, temporary *.runasp.net / *.tryasp.net domains and Let's Encrypt. Exact .NET patch, ANCM patch, secure environment-variable/PFX handling, external PostgreSQL and Resend egress, idle/recycle behavior, memory and HTTPS activation require provider confirmation and hosted testing. | Supabase supports direct and pooled PostgreSQL connections. Actual project version, custom login authentication through session pooling, provisioning-role authority, TLS, API exposure and MonsterASP reachability require live validation. |
| PostgreSQL alternative | MonsterASP advertises PostgreSQL 18, SSL remote access, PgBouncer transaction pooling, 1 GB Free or 2 GB Premium and Premium daily backups. Dedicated roles, CREATEROLE/ADMIN/SET, ownership transfers, default ACLs, separate schemas and a direct or session-mode migration endpoint remain unverified. | Keep Supabase as preferred for the approved Supabase-oriented scripts. Transaction-mode pooling is unsuitable for the current manual migration and session behavior until independently proven otherwise. |

Provider facts were checked 17 December 2026. The commercial restriction and paid-backup terms come from [MonsterASP terms](https://www.monsterasp.net/Terms/). Prices and limits come from [MonsterASP pricing](https://www.monsterasp.net/Pricing/), [.NET 10 hosting](https://www.monsterasp.net/.NET10-Hosting/), [PostgreSQL hosting](https://www.monsterasp.net/PostgreSQL-Hosting/) and [Supabase pricing](https://supabase.com/pricing). Supabase's pause and backup rules are described in its [pausing](https://supabase.com/docs/guides/platform/free-project-pausing) and [backup](https://supabase.com/kb/faqs/platform/free-plan-backups) guidance.

## Configuration contract

The deploy artifact is a framework-dependent net10.0 Release publish with generated ANCM V2 in-process web.config. Local IIS Express and Kestrel integration passed. Hosted runtime and provider controls require validation. Use provider-side protected settings and scoped operator access. Check whether the control panel exposes values to other operators before placing secrets there.

| Setting | Purpose and classification |
|---|---|
| ASPNETCORE_ENVIRONMENT=Production | Required hosted environment. Development-only initialization stays false. |
| ConnectionStrings__DefaultConnection | Required secret. Use eterna_app with exact Supabase endpoint, TLS, bounded Npgsql pooling and timeouts. Provisioning/migration credentials remain out of runtime configuration. |
| Database__AutoInitializeInDevelopment=false | Non-sensitive safeguard. Production/Staging use manual migration. |
| DataProtection__ApplicationName=Eterna.Web | Stable identity. Keep across deployments. |
| DataProtection__CertificateBase64 and CertificatePassword | Required primary PFX and password secrets. RSA private key must be usable by hosted identity. Generate/store outside Git and publish output. |
| DataProtection__PreviousCertificates__0__CertificateBase64 and CertificatePassword | Conditional rotation secrets for decrypting existing keys. Retain older certificates until key-ring recovery is verified. |
| DataProtection__RecoveryRetryInterval and MaintenanceInterval | Non-sensitive validated intervals. Background work pauses when worker is stopped. |
| Site__CanonicalBaseUrl | Set to the approved temporary or branded HTTPS host after validation. |
| Contact__IpHashSecret | Required secret for contact rate/abuse handling. It does not disable submissions. |
| Resend__ApiKey, FromEmail, FromName, NotificationEmail, SendVisitorConfirmation | Conditional email secret and sender/recipient settings. A missing API key does not prevent contact data storage. Use a verified sender only after preview email is authorized. |
| ReverseProxy__ForwardLimit, KnownProxies, KnownNetworks | Set only from observed trusted ingress. Verify forwarded scheme/IP and HTTPS behavior on the host. |
| RateLimiting__ContactPermitLimit, ContactWindowMinutes, GlobalPermitLimit, GlobalWindowMinutes | Non-sensitive limits from appsettings. Validate against actual proxy IP behavior. |
| Company and Site title/description/image settings, AllowedHosts | Non-sensitive public metadata. Review production copy and canonical host before launch. |

The Development connection template `Host=localhost;Port=5432;Database=DATABASE_NAME;Username=postgres;Password=PASSWORD;` belongs only to the user's local environment. `appsettings.Development.json`, User Secrets and local certificate material must stay outside hosted artifacts. The current publish excluded Development settings in Release. The detailed variable table in the [deployment runbook](production-deployment-runbook.md) remains operationally canonical.

## Provisioning and hosted validation

1. Confirm selected plan, terms, region, temporary host, HTTPS, protected settings, exact runtime patch and external egress. Confirm Supabase project version, connection modes, backup/export, region and the authority of its provisioning account before running SQL.
2. Create separate runtime and migration identities only in a separately approved disposable/provider project. Execute `database/production/01-roles-and-schemas.sql` as the authorized provisioner. Verify restrictive default ACLs before migrations.
3. Generate and review both EF migration scripts. Execute them as eterna_migrator over direct or session-compatible connectivity. Execute `02-application-permissions.sql` and `03-data-protection-permissions.sql`; verify ownership, effective grants, migration histories and PostgREST schema isolation before traffic.
4. Set test-only runtime configuration and synthetic PFX material. Validate TLS, custom-role login, published IIS startup, readiness, persistent keys, restart/recycle, cold start, offline response and exact cleanup. For full IIS, require the marked offline HTTP 503. Verify outbound email only with an authorized test endpoint or safe provider test mode.
5. Rehearse backup export and restore into an isolated target. Keep a separately stored encrypted backup of application data and Data Protection keys, with certificate recovery material held separately. Free plans do not provide the required automatic backups.

These steps require separate Phase 7.3B–D authorization. [Provisioning guide](stage-5-supabase-production-setup.md), [database README](../database/production/README.md), [deployment runbook](production-deployment-runbook.md), [recovery runbook](production-recovery-runbook.md).

## Preview and release gates

Before any public evaluation, Phase 7.4 must establish a server-enforced contact submission policy, preview indexing/robots controls, reviewed privacy notice, canonical HTTPS host, approved email sender and real-email policy. A noindex directive does not restrict access. Free hosting cannot be used for the public commercial site under the currently published terms. Premium purchase needs explicit approval. Browser/device acceptance, full IIS offline response, hosted PFX loading, cold-start reliability, memory, backups and provider-to-provider connectivity remain open.

Phase 7.3B should verify account/plan eligibility and provider capabilities without purchasing or deploying. Phase 7.3C should provision an approved Supabase integration project and validate Stage 5 security and connectivity. Phase 7.3D should configure an approved MonsterASP evaluation or eligible hosting site with synthetic data and validate actual IIS, TLS, lifecycle and recovery. Each phase needs separate authorization and an explicit cleanup/recovery record.

## Repository checkpoint

At preflight, the branch was `chore/remove-docker-verification-workflow`, HEAD `69f69a7510ad30ed0e9d15c273d12412ba388fc3`, with ten modified tracked files, 38 untracked files and nothing staged. Tracked changes are approved Stage 4 application/tests and Phase 7.2R package references. Untracked items include Stage 5 SQL, Stage 6 tests/probes, canonical reports/runbooks, root/scoped AGENTS.md, eight skills, global.json and two preserved generated migration SQL files in `.stage6b-71b5f4e847684df092b01714de36c6ad`. The latter are generated evidence, not release source. No unexplained or credential-bearing untracked item was identified by the inventory, though a final secret scan is required before a release checkpoint.

Before hosted deployment, review the complete diff, preserve the generated evidence outside the release input, scan tracked and untracked source for secrets, then create separately reviewed logical commits for Stage 4 lifecycle, Stage 5 database security, Stage 6 probes/tests, Phase 7.2R dependencies/toolchain and canonical documentation/instructions. This is a recommendation only. No Git staging or commit was performed.

## Phase 7.3A closure and 7.3B gate

The user formally approved and closed this preflight on 17 December 2026. Phase 7.3B is authorized only through its explicit gates: confirmation before project creation and a separate approval before remote SQL. The [7.3B provisioning report](stage-7-3b-supabase-provisioning-report.md) records the authenticated Free organization, two unrelated active projects, lack of an established Free slot, and the conditional Eterna project proposal. Phase 7.3C–D, purchases and deployment remain unauthorized.

Subsequently, the user supplied a created Eterna project, and a signed-in dashboard read-only query verified reference `jgokcyoeesthmvqvroqr`, PostgreSQL 17.12 and Ireland (`eu-west-1`). See the 7.3B report for the connection evidence and remaining mutation gate. The earlier Free-slot observation is historical and was not used to alter another project.
