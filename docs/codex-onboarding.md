# Eterna Codex onboarding and verified baseline

**Historical onboarding inspection:** 16 December 2026
**Historical checkout:** `chore/remove-docker-verification-workflow` at `69f69a7` (`production readiness`)
**Purpose:** current checkpoint followed by point-in-time repository orientation and historical stage evidence. This is not deployment approval or stage acceptance.

## Current checkpoint

- **Architecture:** .NET 10 Razor Pages, Clean Architecture, EF Core/Npgsql, PostgreSQL, custom CSS and vanilla JavaScript with GSAP/ScrollTrigger. Preserve the established Eterna brand.
- **Stage 7.3C:** Formally accepted by the user for private preview on MonsterASP at https://eterna.runasp.net/, deployed commit `faf0669`, GitHub Actions run #9 successful. The user accepted database connectivity, IIS startup, Data Protection, preview authentication and contact protection. This checkpoint records that acceptance without repeating hosted checks.
- **Stages 8.0–8.1R:** Audit and creative exploration completed; revised creative direction formally approved. Detailed design evidence is retained in the local project documentation.
- **Stage 8.2:** [Creative website implementation and release](stage-8-2-release.md) integrated into Razor Pages and verified in local Chrome at five widths. Owner reports client brand permission; individual media capture/review deferred. Owner approved the creative direction and authorized private-preview deployment. Pre-release build and targeted website tests passed; final hosted visual acceptance remains pending. Full-suite validation remains an existing CI/deployment gate.
- **Stage 8.2R:** [Mobile hero and site-wide creative integration](stage-8-2r-creative-integration.md) implemented locally and approved by the owner. Stage 8.2 homepage creative direction approved by owner; Stage 8.2 deployed at `94a06311d01df008cc91c0ae30543c6d5dfe63fd` (MonsterASP run #10 successful). Stage 8.2R deployed at `e090d81799a65d4314ee2e2d657087ba4b13de1e` ([CI #30](https://github.com/rodaina02/Eterna/actions/runs/52106182301), [MonsterASP #11](https://github.com/rodaina02/Eterna/actions/runs/52106324046), both successful). Hosted browser verification completed within recorded limits; final owner visual acceptance pending.
- **Next task:** Owner hosted visual review of Stage 8.2R. Reconcile local checkout with the remote without losing existing work before any next implementation. Stage 8.3 client media and portfolio expansion remain on hold; do not start automatically.
- **Deferred:** Public production launch, hosting eligibility and legal/privacy requirements remain separately gated. Preserve the accepted private-preview security and deployment configuration.

The dated observations below retain their historical context, including superseded findings and earlier roadmap numbering. Use this checkpoint for the current creative stage. Recommend a fresh conversation after a completed phase.

## Project at a glance

Eterna — Software & AI Solutions is an existing .NET 10 Razor Pages application using Clean Architecture, EF Core 10, PostgreSQL/Npgsql, custom CSS, vanilla JavaScript, and GSAP/ScrollTrigger. Keep the current editorial visual identity and implementation decisions. Do not restart or replace the stack.

The solution contains Domain, Application, Infrastructure, and Web projects, plus matching Application, Infrastructure, and Web test projects. References observed in the project files follow the intended direction: Domain has no project references; Application references Domain; Infrastructure references Application and Domain; Web references Application and Infrastructure. Infrastructure currently provides EF Core/Npgsql persistence and Resend email; Web owns Razor Pages, hosting, configuration composition, and assets.

The homepage/storytelling and public site are present. Current Work content names CUDDS, Nabila Hayel, ATIIQ, IRON GRIP, Reehan Bahaa, and AfterTale; the seeded client catalog includes those six. Public routes include Home, About, Services, Work, Technologies, Industries, Contact, and Privacy. `/design-system` is marked `noindex, nofollow` and the production route convention removes its selectors; it is not in the primary navigation or sitemap.

## Current repository facts and limits

- Git is on `chore/remove-docker-verification-workflow`, HEAD `69f69a7`, tracking the same named origin branch. No staged changes were present at inspection.
- Recent history is `69f69a7 production readiness`, `5028b34 Verifications and adjustments for deployments`, and `9889c73 Remove temporary Docker verification workflow`.
- Before onboarding edits, there were eight modified tracked files and six groups of untracked Stage 4/5 work: `database/`, three production runbooks/setup documents, and two test files. These appear to be active user work. They were preserved and have not been treated as accepted or staged.
- The Stage 4 health/readiness and Data Protection corrections exist in source and remain in the pre-existing modified working tree. Preserve them; their presence alone is not an integration or production acceptance result.
- **Stage 5 was formally approved by the user on 14 December 2026 at the static implementation/source-verification level.** Local PostgreSQL execution is covered separately by Stage 6A. Supabase integration remains unverified.
- **Hosting decision updated 14 December 2026:** MonsterASP.NET IIS replaces Northflank as the primary application-host target. MonsterASP Free with a temporary subdomain is approved only as an evaluation target subject to provider terms; Premium for official branded launch is a future separately authorized purchase. Supabase Free remains the preferred initial database provider, conditional on limits, backups, network and role compatibility. MonsterASP PostgreSQL is an unapproved alternative pending Stage 5 compatibility/security validation. Docker and WSL are optional; preserve the Docker deployment target for portability.
- Stage 6.0 environment preparation and 6.0R architecture realignment are complete. The user formally approved and closed Stage 6A for local PostgreSQL 16.6 integration on 15 December 2026. The [integration report](stage-6a-postgresql-integration-report.md) retains FAIL → PARTIAL PASS → FAIL → PASS. On the same date the user formally closed Stage 6B for the local published application and Windows IIS Express and authorized Stage 6C. Infrastructure, purchases and deployment require separate authorization.
- Regular local Development uses the user-specified template `Host=localhost;Port=5432;Database=<DATABASE_NAME>;Username=postgres;Password=<PASSWORD>;`. Supply the project database and password privately. Neither value is assumed. Disposable integration fixtures use separate clusters on other ports.
- The repository has no `global.json`. The local toolchain includes SDKs 8.0.134, 9.0.317/9.0.321 and 11.0.101, .NET and ASP.NET Core 10.0.16 and EF CLI 10.0.12. No .NET 10 SDK was listed. Docker/Podman were absent from checked locations. PostgreSQL 16.6 and 18.3 binaries are installed outside PATH. Stage 6B verified IIS Express with ANCM V2. Full IIS, host virtualization details, MonsterASP runtime patch and provider networking remain unverified. See `docs/stage-6-integration-validation-plan.md`.
- `docs/eterna-positioning-audit.md` is a long, dated audit (7 October 2026) that reports unresolved positioning/content issues. Its historical recommendation is not a request to implement marketing changes during onboarding.

## Current launch/configuration concerns observed

These are source observations, not changes made here:

- `src/Eterna.Web/Pages/Privacy.cshtml` still displays “Internal placeholder” and says privacy information will be published later. A source comment requires reviewed privacy language before production contact collection. No legal language was invented.
- `appsettings.json` leaves `Site:CanonicalBaseUrl`, `Resend:ApiKey`, `Contact:IpHashSecret`, and `Company:SocialUrl` empty. It contains the configured contact values `+20 1007200870`, `eterna.eg.ofc@gmail.com`, and `@eterna.tec`. Resend sender and notification addresses default to that Gmail address.
- `appsettings.json` identifies the slogan as “Building Intelligent Legacies,” and describes a software/AI solutions company for modern enterprises. The existing `docs/eterna-positioning-audit.md` argues that current copy and work proof do not support the intended engineering-studio position. No content or brand edits are authorized here.
- Docker packaging is multi-stage .NET 10, uses the `aspnet:10.0` runtime image, sets port 8080, and runs as the image's `app` user. Docker is optional for MonsterASP and is not supported as its deployment format. No Docker build/runtime was verified.
- Production settings only override logging. The deployment/recovery runbooks have now been realigned to MonsterASP IIS and Supabase preference, but are planning documents; they do not demonstrate provider compatibility or deployment acceptance.

## Historical onboarding build and test baseline

Commands run on this checkout:

- `dotnet test tests/Eterna.Application.Tests/Eterna.Application.Tests.csproj -c Release --no-restore --verbosity minimal -m:1` — passed, 25 tests.
- `dotnet test Eterna.slnx -c Release --no-restore --verbosity minimal -m:1` — passed, all three test projects built and 216 tests passed (25 Application, 57 Infrastructure, 134 Web; 0 failed, 0 skipped).
- An initial parallel/default solution invocation failed before useful diagnostics (MSBuild reported Build FAILED with zero warnings and errors). The serial solution run completed successfully; the first invocation's cause was not determined.
- The solution test emits NuGet vulnerability warnings for resolved `Microsoft.AspNetCore.DataProtection` 10.0.0, `System.Security.Cryptography.Pkcs` 10.0.0 (and 9.0.0 in Web), and `System.Security.Cryptography.Xml` 10.0.0. The current [Data Protection advisory](https://github.com/dotnet/aspnetcore/security/advisories/GHSA-9mv3-2cwr-p262) marks versions through 10.0.6 affected and 10.0.7 patched; [Pkcs advisories](https://github.com/dotnet/runtime/security/advisories/GHSA-846f-f764-76mx) include 10.0.0–10.0.12 and are fixed in 10.0.13 (the 9.0 line is fixed in 9.0.21); the [XML advisory](https://github.com/dotnet/runtime/security/advisories/GHSA-23rf-6693-g89p) includes 10.0.0–10.0.9 and is fixed in 10.0.10. This is a concrete outstanding security/dependency issue for a separate authorized remediation and runtime-impact assessment. Do not suppress or change dependencies during documentation-only onboarding.
- CI at `.github/workflows/ci.yml` restores, builds/tests, and publishes using .NET 10 on Ubuntu. CI configuration is evidence of intended checks, not proof that this checkout has passed them.

The Stage 5 authority-check correction task later reported 9/9 targeted `ProductionDatabaseSecurityTests`, a successful Release build and publish, and 217/217 solution tests on its latest successful full run. An earlier full run had one failure in `HealthAndRecoveryTests.Fatal_maintenance_timer_failure_marks_readiness_503_and_stops_cleanly_without_throwing`; the isolated rerun and subsequent full rerun passed. NU1900 was reported because the NuGet vulnerability service could not be reached. These are historical results from the preceding task, not commands rerun during Stage 6.0; NU1900 does not establish that known advisories are resolved.

No Docker build, browser QA, physical-device test, database-backed integration, SQL execution, publish, or deployment was performed by this onboarding work.

## Instructions and reusable workflows

Codex repository instructions use `AGENTS.md` at the root and scoped files near the relevant work. Reusable project skills use `.agents/skills/<skill-name>/SKILL.md`, each with standard `name` and `description` front matter. These are current project-scope conventions documented by OpenAI's [Codex repository guidance](https://developers.openai.com/blog/skills-agents-sdk) and [Codex CLI skill installation reference](https://developers.openai.com/api/reference/cli).

Created for this repository:

- `AGENTS.md` plus scoped instructions under Domain, Application, Infrastructure, Web, Tests, Database, and Docs.
- `.agents/skills/eterna-architecture/` — Clean Architecture and implementation.
- `.agents/skills/eterna-frontend/` — brand, Razor/CSS/JavaScript, animation, and accessibility.
- `.agents/skills/eterna-postgres-security/` — PostgreSQL privileges, migrations, provisioning, and Supabase exposure review.
- `.agents/skills/eterna-production-hosting/` — MonsterASP IIS hosting, optional Docker portability, environment configuration, ingress, health, and release procedures.
- `.agents/skills/eterna-data-protection/` — persistent encrypted keys, certificates, readiness, rotation, and recovery.
- `.agents/skills/eterna-testing-acceptance/` — validation layers and evidence limits.
- `.agents/skills/eterna-engineering-review/` — source audits, change control, and stage approval boundaries.
- `.agents/skills/eterna-figma-workflow/` — future design-to-code workflow; it does not configure a Figma plugin.

No Cursor/Claude rules or earlier Codex skills were found during the repository file inventory. No global Codex configuration was changed. This document references the existing positioning audit and operational runbooks rather than replacing their detailed content.

## Roadmap and next authorized step

1. Stage 5 static implementation/source verification is formally approved by the user. Supabase validation remains outstanding for Phase 7.3.
2. Stage 6A is closed locally. Its historical full suite was 217 passed and 1 failed. The shutdown exception at former line 656 and earlier incidents are tracked in [Stage 6C](stage-6c-lifecycle-and-final-integration-report.md).
3. [Stage 6B](stage-6b-published-integration-report.md) is formally closed locally on Windows Kestrel and IIS Express with ANCM V2. The database-backed fixture used Development with persistent encrypted keys. Production and Staging rejection tests passed. Hosted acceptance remains separately gated. Docker and WSL remain optional.
   - [Stage 6C](stage-6c-lifecycle-and-final-integration-report.md) reproduced the old late-stop exception. Shared shutdown passed 9 focused cases, 45 stress executions and one Release solution run of 226 tests. The user formally approved Stage 6C and closed Phase 7.2 locally on 16 December 2026. The [Phase 7.2R release gate](stage-7-2r-release-security-servicing-plan.md) has approved remediation execution, recorded in the [servicing execution report](stage-7-2r-servicing-execution-report.md), with IIS offline acceptance still open before Phase 7.3. Carry the unexplained IIS startup timeout into hosted cold-start acceptance. The separate NuGet advisory assessment and release SDK requirement remain open.
4. Before any hosted preview, resolve the MonsterASP Free terms conflict for a public Eterna company/lead-generation site; Free terms prohibit commercial purpose and production personal-data processing. No purchase is authorized. Before production, also revalidate provider/region/price, TLS, external DB access, backups, runtime patch, privacy, email, noindex/canonical-host and recovery assumptions.
5. Address privacy notice, email configuration, preview noindex, dependency advisories, canonical host, and positioning/content blockers through their own authorized work. This architecture update did not change application code.

6. **Phase 7.3 — Free hosting infrastructure preparation** (only after provider-terms gate), **7.4 — Preview release preparation**, **8 — Hosted preview deployment**, **9 — Official production launch**, and **10 — Ongoing website evolution** follow the approved roadmap in `docs/stage-6-integration-validation-plan.md`. These are future phases, not current approvals.

## Canonical references

- Architecture and build: `Eterna.slnx`, `Directory.Build.props`, and the four source project files.
- Current Stage 4 state: `docs/stage-4-health-readiness-recovery.md` and its implementation/tests.
- Stage 5: `database/production/README.md`, numbered SQL scripts, `docs/stage-5-supabase-production-setup.md`, and `tests/Eterna.Infrastructure.Tests/ProductionDatabaseSecurityTests.cs` (currently untracked at onboarding baseline).
- Deployment and recovery: `docs/production-deployment-runbook.md` and `docs/production-recovery-runbook.md` (currently untracked at onboarding baseline).
- Current website positioning/content audit: `docs/eterna-positioning-audit.md`.
- CI: `.github/workflows/ci.yml`.

## Phase 7.2R execution status

SDK 10.0.405 is installed and pinned, and the approved references are serviced to 10.0.16. The current audit is clear and the full suite passed 226 tests. Published Kestrel and cross-version key/antiforgery continuity passed. IIS startup passed, but its offline transition failed the existing deadline. The completed servicing remains accepted. The original IIS offline acceptance condition failed on focused reproduction and awaits a decision on the proposed acceptance policy. Preserve previous Phase 7.2 acceptance and the hosted cold-start finding.

The final targeted IIS investigation reproduced the original HTTP acceptance failure. ANCM detected the offline marker and IIS Express was observed to have exited cleanly at the cleanup poll. Runtime database sessions were first observed at zero 0.234 seconds after marker creation. The standalone listener closed without a marked 503 in one of two executions. The existing gate remains open for review of the proposed IIS Express versus full IIS acceptance criteria. See the [execution report](stage-7-2r-servicing-execution-report.md#final-targeted-iis-acceptance).

Phase 7.2R passed local release-security servicing and integration acceptance after three successful standalone IIS Express runs under the approved criterion. Formal closure awaits review. Full IIS and MonsterASP still require the marked HTTP 503. See the [execution report](stage-7-2r-servicing-execution-report.md#approved-standalone-iis-express-acceptance-correction). Phase 7.3 remains unauthorized.

Phase 7.2R was formally closed by the user on 17 December 2026 at local scope. [Phase 7.3A preflight](stage-7-3-hosted-infrastructure-preflight.md) is authorized for research and planning. Phase 7.3B–D, provisioning, purchases and deployment require separate authorization. Historical Stage 7.2R failures remain in its execution report.


Phase 7.3A preflight was completed on 17 December 2026. The [canonical preflight](stage-7-3-hosted-infrastructure-preflight.md) confirms MonsterASP Free is evaluation-only under current terms and identifies Premium Single as the lowest advertised eligible public-site tier, subject to purchase approval. Supabase remains the preferred database pending hosted compatibility. Phase 7.3B–D, purchases and deployment require separate authorization.

Phase 7.3A was formally approved and closed by the user on 17 December 2026. Phase 7.3B preparation is authorized, with separate approval gates before Supabase project creation and remote SQL. The connected Free organization currently lists two unrelated active projects; no Free slot is established. See the [Stage 7.3B provisioning report](stage-7-3b-supabase-provisioning-report.md). No Eterna project has been created or provisioned.

The user subsequently supplied a newly created Eterna Supabase project, `jgokcyoeesthmvqvroqr`. Browser sign-in and read-only dashboard SQL verified an authenticated `postgres` database session on PostgreSQL 17.12 in `eu-west-1`. This supersedes the earlier no-project observation. Supabase MCP still lacks access to this reference. Version and authority review, credentials, migrations, provisioning SQL and Data API isolation remain open; remote SQL mutation requires the separate Stage 7.3B.4 approval gate.

On 18 December 2026, a [PostgreSQL 17 pre-provisioning review](stage-7-3b-supabase-provisioning-report.md#18-december-2026--postgresql-17-pre-provisioning-review) found no demonstrated source-level version incompatibility. Read-only catalog inspection confirmed the managed `postgres` login and database ownership, but the Eterna role/object, PUBLIC ACL, membership and default-ACL inventory remains incomplete. No remote mutation was authorized or performed; the exact batch still requires approval.

The subsequent [final managed inventory](stage-7-3b-supabase-provisioning-report.md#18-december-2026--final-managed-inventory-and-execution-approval-gate) completed the relevant membership, ACL, Data API and Free backup checks for project `jgokcyoeesthmvqvroqr`. No Eterna roles or objects exist. The proposed batch specifies SQL 01, protected role credentials, reviewed EF SQL for both contexts, SQL 02/03, verification and a separately approved Data API disablement before migrations. Remote mutation authority, generated EF SQL and hosted connectivity remain unverified; seek explicit batch and provider-setting approval before execution. No Phase 7.3C/D or deployment approval is implied.

**Phase 7.3B current execution (18 December 2026):** The user approved the Eterna-only batch. Data API was disabled and remained off after dashboard reload. The exact approved SQL 01 (SHA-256 `23DA6E…1B09`) committed on PostgreSQL 17.12 as `postgres`; read-only postchecks found the two restricted Eterna roles, no outgoing memberships or effective database CREATE, the migrator-owned `data_protection` schema and no unsafe relevant defaults. Idempotent EF SQL for both contexts was generated and fully reviewed offline with SDK 10.0.405; exact hashes and files are in the [Stage 7.3B report](stage-7-3b-supabase-provisioning-report.md#18-december-2026--authorized-execution-through-the-migration-hold-point). **Provisioning is paused at the credential and migration review hold point.** Passwords, migrator TLS login, remote migrations, SQL 02/03 and final permissions remain incomplete. No application deployment, traffic, real records or Phase 7.3C/D authorization is implied.

**Phase 7.3B provisioning completion (18–19 December 2026):** The user released the exact migration-hash hold point. Both dedicated role passwords were entered and stored privately by the operator; their certificate-validated Session pooler logins succeeded. The reviewed application and Data Protection EF SQL and unchanged permission scripts committed as `eterna_migrator`. A Windows PowerShell helper quote-passing error stopped the first attempt after the application migration had committed; catalog inspection established that checkpoint, and the corrected helper resumed without rerunning it. Independent read-only catalog checks found expected histories, migrator ownership, exact runtime table and identity-sequence privileges, no history access, no outgoing Eterna memberships, no effective database CREATE, and zero contact/client/key rows. See the [Stage 7.3B execution report](stage-7-3b-supabase-provisioning-report.md#18-december-2026--remote-provisioning-continuation-and-acceptance). **Phase 7.3B remote provisioning passed within its authorized scope; formal closure and Phase 7.3C require user approval.** No hosted runtime, synthetic write/deny probe, backup/restore, MonsterASP deployment or real data processing has been validated.

**19 December 2026 — formal Stage 7.3B closure and Stage 7.3C read-only gate:** The user approved the remote-provisioning PASS and formally closed Stage 7.3B. Preserve its interrupted/resumed migration history above. The [Stage 7.3C managed database report](stage-7-3c-managed-database-acceptance-report.md) records current project/pooler DNS and TCP, certificate-validated handshake up to password authentication, connector TLS and catalog privileges, and the dashboard's disabled Data API state. Actual synthetic allow/deny SQL, Npgsql/Supavisor behavior, Data API HTTP denial, encrypted-key initialization, published-app startup and backup/restore remain unexecuted and require a separate controlled remote integration approval. Stage 7.3C is not closed; MonsterASP creation and deployment remain unauthorized.

**19 December 2026 — Stage 7.3C controlled execution:** The user approved the remote integration batch. An operator-run, target-guarded `eterna_app` helper reported completion of 21 transaction/savepoint-contained SQL allow/deny assertions; independent catalog checks found zero client/contact/key rows, zero permanent probe objects and zero remaining probe backends. A bounded Npgsql 10 probe passed VerifyFull connection, prepared statement, same-backend pool reuse/reset and four reconnects. Its first pre-canceled connection attempt did not establish an actual fault; one focused rerun observed cancellation of a bounded read-only command and a healthy following connection. The Eterna dashboard still shows Data API disabled; two publishable-key GETs returned HTTP 503. The operator has **no durable secure PFX/password storage ready**, so persistent encrypted key initialization and the published Production-compatible application were not started. Matching PostgreSQL 17 export and isolated restore tooling is absent; no backup rehearsal occurred. [Stage 7.3C remains PARTIAL PASS](stage-7-3c-managed-database-acceptance-report.md#19-december-2026--authorized-controlled-execution), with no non-synthetic data, deployment or Stage 7.3D authorization.
