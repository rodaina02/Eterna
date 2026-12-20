# Phase 7.2 Stage 6A — PostgreSQL 16 Integration Report

- **Run date:** 15 December 2026
- **Branch / HEAD:** `chore/remove-docker-verification-workflow` / `69f69a7510ad30ed0e9d15c273d12412ba388fc3`
- **Initial execution verdict:** **FAIL**. This historical result is preserved below; it demonstrated that restricted CREATEROLE provisioning failed before its ADMIN/SET fallback.
- **Latest status:** **PASS, formally approved and closed by the user on 15 December 2026 for local PostgreSQL integration.** The historical FAIL → PARTIAL PASS → FAIL → PASS sequence remains below. Supabase validation stays in Phase 7.3.
- **Scope:** Native PostgreSQL 16.6 only. This is not Supabase, MonsterASP, application-container, or production validation.

## Environment and isolation

PostgreSQL 16.6 64-bit was run from the existing installation at `C:\Program Files\PostgreSQL\16\bin`. The verified tools were `postgres.exe`, `initdb.exe`, `pg_ctl.exe`, `psql.exe`, and `pg_config.exe`; all reported version 16.6. Port 55432 was busy at the loopback bind probe, so disposable runs used port 55433 and bound only to `127.0.0.1`. Each run used a unique new data directory, SCRAM-SHA-256 authentication, random synthetic passwords, explicit host/port/user/database parameters, and target identity checks for address, port, PostgreSQL version, and `data_directory`.

Primary evidence run identifiers: fresh provisioning/migrations `e8691dc129da46acab2b4914601c8098`; schema-specific default-ACL rerun `c231d064309c4c46be7c38710f8e200b`; runtime permission matrix `e288d9d00dd1437fafb6937f4d2c6721`; membership and adoption authority run `ba0f69699f18450e928c25a94eb9005f`. A separate target-identity check interrupted before SQL writes. All identified run directories were removed after confirming their exact paths and loopback listeners were stopped.

Every cluster created for the runs was stopped or confirmed stopped, its loopback listener was verified closed, and its exact run directory was removed. No existing PostgreSQL data directory or Windows service was used. Credentials and generated SQL were kept in run-local temporary files and removed; no password or connection string is recorded here.

.NET tooling observed: SDK `11.0.101` (no .NET 10 SDK installed), ASP.NET Core/.NET runtime `10.0.16`, and EF Core CLI `10.0.12`. The two migration SQL files were generated successfully with `dotnet ef migrations script --no-build` for `EternaDbContext` and `DataProtectionKeyContext` (exit code 0; 2,323 and 983 bytes respectively). They were executed as `eterna_migrator` in fresh-database testing and as a separate fixture owner in adoption testing. A normal build-on-generation attempt failed; see validation below.

## Executed results

| Area | Observed result |
|---|---|
| Fresh superuser provisioning | **PASS.** Actual `01-roles-and-schemas.sql` completed. Both Eterna roles were LOGIN, NOSUPERUSER, NOCREATEDB, NOCREATEROLE, NOINHERIT, NOREPLICATION, NOBYPASSRLS. |
| Database ACLs and TEMP | **PASS.** With PUBLIC TEMP present and direct CREATE/TEMP grants seeded to both Eterna roles, Step 1 removed direct grants and effective database CREATE while permitting inherited TEMP. PUBLIC ACL remained `CONNECT,TEMPORARY` before and after. A second database with PUBLIC TEMP revoked and direct Eterna TEMP/CREATE seeded also provisioned; effective TEMP and CREATE were false afterward. |
| Default ACL cleanup | **PASS for catalog defaults.** Unsafe global and `public` table/sequence defaults seeded for PUBLIC, `eterna_app`, `anon`, and `authenticated` were removed by Step 1. Unsafe `data_protection` schema-specific defaults were then seeded and removed by rerunning Step 1. Structured `pg_default_acl`/`aclexplode` assertions returned no remaining relevant entries. A default grant owned by an unrelated fixture role remained. |
| EF migrations and post-migration scripts | **PASS.** Both generated migration SQL sets ran as `eterna_migrator`; actual `02-application-permissions.sql` and `03-data-protection-permissions.sql` completed. PostgreSQL emitted benign “no privileges could be revoked/granted for public” warnings in Step 2; the transaction committed. |
| Existing-object adoption | **PASS.** Both migration sets first created application and Data Protection objects as fixture owner `s6_owner`. Step 1 transferred `data_protection` schema ownership and left effective migrator database CREATE false. Steps 2–3 transferred all five managed tables and the identity sequence to `eterna_migrator`. |
| Runtime permissions | **PASS for exercised operations.** As `eterna_app`, Clients SELECT, ContactSubmissions INSERT/UPDATE, and DataProtectionKeys INSERT with identity `RETURNING` succeeded. Clients INSERT, ContactSubmissions DELETE, DataProtectionKeys UPDATE/DELETE, both migration-history SELECTs, persistent CREATE, and `SET ROLE eterna_migrator` failed with SQLSTATE `42501`. Effective-privilege assertions for the approved positive grants (including ContactSubmissions UPDATE, DataProtectionKeys INSERT, and sequence USAGE), database CREATE, and migration-history isolation passed. ContactSubmissions SELECT and DataProtectionKeys SELECT were not separately executed. |
| Role memberships | **PASS for outgoing-edge rejection.** Step 1 rejected direct non-privileged app membership, direct `pg_read_all_data` membership, an indirect app→group→privileged-role path, and an outgoing migrator membership. A separate incoming `s6_incoming` membership in `eterna_migrator` did not prevent Step 1 from succeeding. |
| Static regression tests | **PASS.** Nine `ProductionDatabaseSecurityTests` passed. These are source checks, not database authorization evidence. |

New-object ACL assertions against created probe tables/sequences were not completed: my probe query called `aclexplode` on an empty zero-dimensional ACL array and failed with “ACL arrays must be one-dimensional.” This was a harness error after Step 1 and its default-ACL rerun had succeeded. It is not counted as a Stage 5 defect; direct object ACL inspection remains outstanding.

## Blocking integration finding

### Restricted CREATEROLE caller cannot reach the ADMIN/SET fallback

**Source:** [01-roles-and-schemas.sql](../database/production/01-roles-and-schemas.sql), role-hardening block at lines 88–95 (PostgreSQL reported the failing statement at SQL line 98); intended fallback at lines 162–177.

A vanilla PostgreSQL 16.6 fixture used a non-superuser LOGIN CREATEROLE role with an incoming `eterna_migrator` membership having ADMIN OPTION, INHERIT FALSE, SET FALSE. Running Step 1 as that role failed before the membership-authority block:

```text
ERROR: permission denied to alter role
DETAIL: Only roles with the SUPERUSER attribute may change the SUPERUSER attribute.
CONTEXT: ALTER ROLE eterna_migrator ... NOSUPERUSER ...
```

The failed script transaction rolled back. The fallback’s `pg_has_role(..., 'MEMBER WITH ADMIN OPTION')`, `GRANT ... WITH SET TRUE`, and post-grant SET check were not reached. The same role-hardening statement also prevents the no-authority caller test from isolating the intended actionable authority failure.

**Why it matters:** PostgreSQL treats an `ALTER ROLE` statement that specifies the SUPERUSER attribute as a superuser-only operation, even when the target already has `NOSUPERUSER`. The script precondition allows CREATEROLE, and its documented control flow claims to accept an authorized non-superuser ADMIN membership and establish SET authority. In PostgreSQL 16 that caller cannot reach that code.

**Minimal correction recommendation:** Either make superuser provisioning an explicit, enforced contract and remove the unsupported non-superuser fallback, or split role-attribute hardening so non-superusers never attempt to set the SUPERUSER attribute and instead fail closed if either dedicated role is already superuser. Preserve the intended role-attribute checks and then rerun CREATEROLE ADMIN/SET FALSE, existing membership option preservation, no-authority, and rollback cases. No Stage 5 source was changed in this run.

This is a concrete compatibility defect in the non-superuser provisioning path. Supabase's actual provisioning-role attributes remain unknown until separately authorized Supabase integration.

## Not executed / Stage 6 boundary

- No-authority error-path isolation after the membership check; the earlier role-hardening error prevented it.
- Successful restricted-administrator provisioning and observed preservation of ADMIN/INHERIT options while changing SET FALSE to TRUE.
- Rollback after a membership grant that had actually executed.
- Optional `anon`/`authenticated` roles absent.
- New object ACL verification after migrations using a corrected catalog probe.
- Full repeatability of Steps 2–3 in the same fixture.
- Runtime temporary-object shadowing and Npgsql pooled-connection reset.
- Actual Npgsql application query path; these authorization probes used `psql`.
- Supabase PostgreSQL version, provisioning role, TLS, Supavisor, Data API exposed schemas, PostgREST behavior, and Supabase-specific role grants.

These remain Stage 6A follow-up validation. Stage 6B and Stage 6C were not started.

## Commands and validation

- PostgreSQL tools: `postgres.exe --version`, `initdb.exe --version`, `pg_ctl.exe --version`, `psql.exe --version`, `pg_config.exe --version` — all PostgreSQL 16.6.
- Migration generation: `dotnet ef migrations script --no-build --project src/Eterna.Infrastructure/Eterna.Infrastructure.csproj --startup-project src/Eterna.Web/Eterna.Web.csproj --context EternaDbContext --configuration Release --output <run-temp>/app.sql` — exit 0.
- Migration generation: same command with `--context DataProtectionKeyContext` and `<run-temp>/dp.sql` — exit 0.
- `dotnet build Eterna.slnx --configuration Release --no-restore --verbosity minimal -m:1` — exit 0, 6 NU1900 warnings, 0 errors. MSBuild server startup failed and fell back to in-process builds.
- `dotnet test tests/Eterna.Infrastructure.Tests/Eterna.Infrastructure.Tests.csproj -c Release --no-restore --filter 'FullyQualifiedName~ProductionDatabaseSecurityTests' --verbosity minimal -m:1` — exit 0, 9 passed, 0 failed, 0 skipped; NU1900 warnings and a VSTEST_ARTIFACTS_DIRECTORY fallback notice.
- The first build-on-generation EF command exited 1 after MSBuild server fallback and “Build failed”; the subsequent explicit no-restore Release build succeeded, and `--no-build` generation succeeded. NuGet vulnerability metadata remained unavailable. NU1900 is not evidence that known advisories are resolved.
- `git diff --check` — exit 0 before this report was written; repeat after the documentation edit. Untracked documentation must also be inspected directly.

The SQL scripts were invoked with explicit `-X`, host `127.0.0.1`, port `55433`, role, database, and `ON_ERROR_STOP=1`. No production or remote endpoint was contacted.

## Initial execution final state (historical)

The eight pre-existing tracked Stage 4 modifications and pre-existing untracked Stage 5/Codex onboarding files were preserved. No application code, migrations, dependencies, Docker configuration, production SQL, or existing Codex skills were changed. The only authorized repository edits for this Stage 6A run are this evidence report and the execution-status update in the canonical Stage 6 integration plan.

No database, role, data directory, password, certificate, or test credential was retained. No SQL was run against an existing database or remote service. Nothing was staged, committed, pushed, deployed, or used to start Stage 6B/6C.

**Recommendation:** Do not close Stage 6A yet. Resolve the demonstrated restricted-provisioner behavior in a separately reviewed Stage 5 corrective pass (or formally narrow/enforce the caller contract), then rerun the unexecuted vanilla PostgreSQL cases and obtain separate authorization for any Supabase-specific validation. This report does not approve Stage 5 or production deployment.

## Corrective Stage 6A execution — 15 December 2026

The initial FAIL remains part of the record. The source was corrected under the separately authorized authority-correction task; this section reports the actual current source and tests.

### Corrections exercised

- Role creation now uses `CREATE ROLE %I WITH LOGIN NOINHERIT`, relies on PostgreSQL 16's false defaults for restricted attributes, alters existing roles only when catalog values differ, and verifies the complete role-attribute postcondition. Non-superusers fail closed on existing `SUPERUSER`/`REPLICATION` targets and when they lack their own `CREATEDB`/`BYPASSRLS` authority to remove those attributes.
- The ADMIN/SET fallback adds only a grantor-specific `INHERIT FALSE, SET TRUE` membership. PostgreSQL catalog evidence showed the original creator membership (ADMIN true, INHERIT false, SET false) remains and the fallback adds a separate ADMIN false, INHERIT false, SET true row. Effective SET is checked afterward.
- Restricted fresh provisioning now performs `data_protection` ACL changes under `SET LOCAL ROLE eterna_migrator`. Restricted adoption additionally executes `ALTER SCHEMA` as its existing owner; it grants that owner only missing database CREATE, temporarily adds a narrow owner-to-migrator SET membership only when needed, and revokes those additions in the same transaction. The successful adoption left no effective database CREATE on either role and no temporary owner membership.

### Corrective live scenario results

| Area | Result and live evidence |
|---|---|
| Fresh superuser and restricted CREATEROLE provisioning | **PASS.** Current `01-roles-and-schemas.sql` completed in PostgreSQL 16.6 as superuser and as a non-superuser CREATEROLE database owner. Fresh roles had all required attributes; optional `anon`/`authenticated` roles were absent in the restricted fresh fixture. |
| ADMIN/SET options | **PASS.** PostgreSQL catalog showed the original membership options preserved and the narrow fallback row added; effective SET was true. |
| Attribute hardening | **PASS.** Existing `SUPERUSER` and `REPLICATION` targets failed closed; unsafe `BYPASSRLS`/`CREATEDB` failed when the restricted caller lacked that attribute, then were removed when the caller held it. Incorrect LOGIN, CREATEROLE and INHERIT values were corrected. Final attributes matched the required policy. |
| Missing authority | **PASS.** A CREATEROLE caller lacking ADMIN OPTION failed with the intended actionable error before mutating the target roles. |
| Restricted schema adoption | **PASS.** A CREATEROLE administrator with SET authority to the old owner and ADMIN OPTION on `eterna_migrator` transferred the schema. The temporary database CREATE and owner membership were removed; effective CREATE was false afterward. |
| Membership rollback | **PASS.** A later ownership-authority failure occurred after the fallback SET membership grant. Before/after `pg_auth_members` snapshots showed that the grant made inside Step 1 was rolled back; pre-existing incoming memberships remained unchanged. |
| Unsafe membership paths | **PASS by prior live evidence.** Direct and indirect outgoing membership cases from the initial run remain applicable: the membership query and direction logic were not changed by this correction. Incoming administrator membership is still permitted. |
| Database CREATE/TEMP policy | **PASS.** Latest source passed both PUBLIC TEMP present and absent fixtures. Direct CREATE/TEMP grants were removed, effective database CREATE was false, effective TEMP matched PUBLIC, and the PUBLIC database ACL entries were preserved. Persistent DDL as `eterna_app` failed with SQLSTATE `42501`. |
| Default ACL cleanup and new objects | **PASS.** Unsafe global and schema-specific table/sequence defaults to PUBLIC, `eterna_app`, `anon`, and `authenticated` were removed. New tables and sequences created as `eterna_migrator` in both managed schemas had owner-only ACLs and no effective target-principal access. An unrelated role's defaults remained. Steps 2 and 3 detected unsafe global/schema defaults, then passed after Step 1 cleanup. |
| Migrations and permission scripts | **PASS.** Both current EF migration SQL sets ran as `eterna_migrator`; Steps 2 and 3 completed and reran successfully. Owners, migration histories, and Data Protection identity sequence were verified. |
| Runtime permissions | **PASS.** With valid synthetic fixtures, `eterna_app` selected Clients, ContactSubmissions and DataProtectionKeys, inserted/updated contact data, and inserted a Data Protection key using the identity sequence. Prohibited Clients writes, ContactSubmissions DELETE, DataProtectionKeys UPDATE/DELETE and sequence `setval`, both migration-history reads, and `SET ROLE eterna_migrator` failed with SQLSTATE `42501`. |
| Npgsql pooling/temp shadow | **PASS.** The opt-in probe used the production `AddInfrastructure` registration and shared `NpgsqlDataSource` on Npgsql 10.0.0. The same backend PID was reused; after close/reopen, the temp `Clients` relation was absent, `application_name` reset, and unqualified lookup matched the persistent public relation. |

### Corrective source/test/documentation changes

- `database/production/01-roles-and-schemas.sql`: authority-aware role creation/hardening, narrow SET fallback, owner-scoped schema ACL operations, restricted existing-schema adoption grants/transfers/revocations.
- `tests/Eterna.Infrastructure.Tests/ProductionDatabaseSecurityTests.cs`: bounded control-flow assertions for role hardening and owner-scoped adoption; still static evidence only.
- `tests/Eterna.Infrastructure.Tests/PostgresPoolResetIntegrationTests.cs`: opt-in live Npgsql pooled temp-shadow/reset probe.
- `database/production/README.md` and `docs/stage-5-supabase-production-setup.md`: required restricted authority, owner role switching, and temporary adoption privileges.
- `docs/stage-6-integration-validation-plan.md`, this report and `docs/codex-onboarding.md`: updated Stage 6A evidence/status; the initial FAIL is retained.

### Remaining local evidence gap and provider boundary

A deliberately induced failure after the temporary database CREATE grant was not demonstrated. A local event-trigger probe did not fire for `ALTER SCHEMA`; that attempt therefore completed a successful adoption and is not rollback evidence. The transaction did demonstrate rollback after the actual SET membership change, and successful adoption demonstrated cleanup of both temporary privileges. The plan retains the explicit controlled-failure-after-database-CREATE scenario for follow-up before declaring all Stage 6A rollback cases complete.

Supabase provisioning-role capabilities, Supavisor session pooling, external TLS, Supabase PostgreSQL version, Data API exposure and PostgREST isolation remain unverified. Native PostgreSQL 16.6 results do not establish Supabase compatibility or production readiness.

All corrective-run clusters were created under unique `.stage6a-<run-id>` directories, bound only to a verified free loopback port, positively identified before writes, stopped with `pg_ctl`, and removed by exact path. Every listener check reported closed. No existing cluster/service, remote provider, Stage 6B/6C work, or production environment was accessed.

### Final repository validation for the corrective pass

- `dotnet --version` — `11.0.101`; `dotnet ef --version` — `10.0.12`; resolved Npgsql — `10.0.0`. No .NET SDK or package was installed or changed.
- `dotnet test tests/Eterna.Infrastructure.Tests/Eterna.Infrastructure.Tests.csproj -c Release --no-restore --filter 'FullyQualifiedName~ProductionDatabaseSecurityTests|FullyQualifiedName~PostgresPoolResetIntegrationTests' --verbosity minimal -m:1` — exit 0, 10 passed, 0 failed, 0 skipped. This normal run does not exercise the opt-in live probe; its separate live run above passed 1/1 while the disposable cluster was available.
- `dotnet build Eterna.slnx --configuration Release --no-restore --verbosity minimal -m:1` — exit 0, 0 errors, 6 NU1900 warnings. The NuGet vulnerability service was unreachable; advisory status remains unresolved. MSBuild fell back to in-process build after the server was unavailable.
- `dotnet test Eterna.slnx --configuration Release --no-restore --verbosity minimal -m:1` — exit 1. Application tests passed 25/25 and Infrastructure tests passed 59/59. Web tests reported 133 passed and 1 failed (134 total): `HostingCompatibilityTests.Design_system_is_available_in_development_and_unroutable_outside_development` threw `ObjectDisposedException` for a disposed `CancellationTokenSource` in `DataProtectionKeyStoreWarmupHostedService.StopAsync` at `src/Eterna.Web/Hosting/DataProtectionKeyStoreWarmup.cs:656`, during `WebApplicationFactory` disposal. This is a current full-suite failure in the pre-existing Stage 4 lifecycle area; no Stage 4 test or application code was changed. It is separate from PostgreSQL scenarios and remains unresolved.
- `dotnet publish src/Eterna.Web/Eterna.Web.csproj --configuration Release --no-restore --verbosity minimal -m:1` — exit 0; Release publish output produced. NU1900 warnings and the in-process MSBuild fallback notice were emitted.
- A first full-test CLI launch exited 1 before test startup because sandbox policy denied a .NET telemetry registry read. The full suite was retried with `DOTNET_CLI_TELEMETRY_OPTOUT=1` for that process; telemetry configuration was not written to the repository.
- `git diff --check` — exit 0. A direct trailing-whitespace scan of every changed tracked and untracked file also found none. The latter is necessary because Git's diff check does not inspect untracked files.

The full solution test failure does not invalidate the live PostgreSQL evidence, but remains an unresolved release-readiness issue and is not represented as a passing solution run. Stage 6A remains **PARTIAL PASS / open**, both because the failure-after-temporary-database-CREATE rollback case is not proved and because the intermittent Web hosted-service lifecycle failure recurred in a distinct shutdown path. The latter belongs to the separately gated Stage 6C investigation; it was preserved, not altered or suppressed.

## Final targeted execution — 15 December 2026

**Verdict: FAIL / Stage 6A open.** The rollback evidence gap is closed. The live membership probes demonstrated a separate policy defect in Step 1; production SQL was not changed. The initial FAIL and subsequent PARTIAL PASS above are historical results.

### Fault injection and adoption

The reusable probe is tests/integration/stage-6a-authority-probes.ps1. It copies the current Step 1 into a unique disposable run directory and inserts assertions immediately after the unique EXECUTE granting CREATE to eterna_migrator. The restricted path has already granted CREATE to the old schema owner; the superuser path grants only to the migrator. The copy emits S6A_GRANT_REACHED after checking effective privileges and raises S6A_INJECTED_AFTER_CREATE (SQLSTATE P6001). This is an intentional test-only failure, not a naturally occurring production error.

| Fixture | Before | Inside transaction | Independent reconnect after failure | Unmodified Step 1 |
|---|---|---|---|---|
| Restricted database owner | Schema s6_owner; migrator and owner CREATE false; unrelated CREATE true | Both CREATE true; owner grant added | Exact database ACL, role attributes, relevant memberships and schema owner match before | Exit 0; owner becomes eterna_migrator, temporary CREATE false for both |
| Superuser | Same initial fixture | Migrator CREATE true; no temporary owner grant | Exact snapshot matches before | Exit 0; schema adopted, migrator CREATE false |

The fixture database ACL before and after rollback was {=Tc/s6_admin,s6_admin=CTc/s6_admin,s6_unrelated=C/s6_admin}. After successful adoption only the intended CONNECT grants were added; the unrelated CREATE grant remained. The snapshot comparison includes grantors and membership options.

### Membership-option defect

At Step 1 lines 212 and 278 the fallback issues GRANT eterna_migrator WITH INHERIT FALSE, SET TRUE. In the same-grantor fixture, s6_admin had ADMIN TRUE from postgres and a separate self-granted membership with ADMIN FALSE, INHERIT TRUE, SET FALSE. The fallback changed that self-granted row to ADMIN FALSE, INHERIT FALSE, SET TRUE. Effective SET was established, but existing INHERIT was changed.

Different-grantor fixtures with INHERIT FALSE and TRUE, same-grantor INHERIT FALSE, multiple grantors, and a new incoming grant preserved existing ADMIN/INHERIT options. The new grant had INHERIT FALSE. An inaccessible indirect grantor fixture failed with PostgreSQL's 'no possible grantors' and left the catalog unchanged; it does not provide usable grant authority.

At lines 318 and 359–360, the adoption path also mistakes an existing grantor-specific owner membership for a newly created one. With grantor s6_admin, role eterna_migrator, member s6_owner, and options ADMIN TRUE, INHERIT TRUE, SET FALSE, successful adoption removed the entire pre-existing row. This is a separate demonstrated loss of authority. Other grantor rows were preserved.

Proposed correction for separate approval: inspect the grantor-specific row before changing it. For an existing row, change only SET, preserving ADMIN and INHERIT; for a new row, retain the narrow INHERIT FALSE grant. For temporary owner access, restore the original SET option on an existing row and revoke only a row actually created by the procedure, scoped to its grantor. A direct PostgreSQL 16.6 probe of SET TRUE followed by SET FALSE preserved ADMIN TRUE and INHERIT TRUE for the same grantor. This is evidence for the primitive, not validation of a corrected production implementation. Apply the distinction to both administrator fallback sites and the owner adoption path, then rerun these fixtures.

### Evidence and validation boundaries

The earlier live report supplies evidence for optional Supabase roles absent, missing restricted authority, fresh table/sequence ACLs, unsafe-default detection by Steps 2/3, existing-object adoption, membership rollback and Npgsql backend reuse/reset. Those independent scenarios were not repeated. The current probes cover the remaining rollback and membership-option cases.

The initial full probe invocation completed 10 scenarios (exit 0 before policy-failure assertions were added). Its catalog output demonstrated the defect. The owner-only follow-up demonstrated the removed membership. The candidate-options-only probe exited 0. The subsequent policy assertions correctly failed against that earlier production source.

The targeted ProductionDatabaseSecurityTests run passed 9/9 (exit 0); it is static and did not connect to PostgreSQL. SDK 11.0.101, EF CLI 10.0.12, PostgreSQL 16.6. NU1900 and the VSTEST_ARTIFACTS_DIRECTORY fallback notice persisted. No full-suite rerun was performed. The preceding full suite remains 217 passed, 1 failed: Application 25, Infrastructure 59, Web 133 passed and 1 failed. The disposed CancellationTokenSource in DataProtectionKeyStoreWarmupHostedService.StopAsync, line 656, during HostingCompatibilityTests.Design_system_is_available_in_development_and_unroutable_outside_development remains an unresolved Stage 6C lifecycle and release-readiness blocker alongside the earlier maintenance/shutdown failure. Production deployment remains blocked.

Commands and results:

- `& .\tests\integration\stage-6a-authority-probes.ps1` — exit 0 for the initial completed probe run before the policy assertion was added; catalog output showed the INHERIT change. The current probe is designed to fail on that change.
- `& .\tests\integration\stage-6a-authority-probes.ps1 -OwnerMembershipOnly` — final run exit 1 as expected: existing membership options changed during owner adoption. The unmodified SQL completed successfully, but the probe rejected the resulting catalog state.
- `& .\tests\integration\stage-6a-authority-probes.ps1 -CandidateOptionsOnly` — exit 0; the SET-only primitive preserved ADMIN and INHERIT and restored the initial row.
- `dotnet test tests/Eterna.Infrastructure.Tests/Eterna.Infrastructure.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~ProductionDatabaseSecurityTests --verbosity minimal -m:1` — exit 0, 9 passed. CLI telemetry was disabled for this process only.
- `dotnet --version`, `dotnet ef --version`, and `postgres.exe --version` — exit 0.
- The Npgsql opt-in test was not rerun: the previous live 1/1 result remains applicable because neither Npgsql nor the pooling probe changed. No full solution test was rerun.

All run directories and instrumented copies were removed. Completed runs stopped their exact clusters and checked the listener; an interrupted startup attempt was checked for an inactive process and closed listener before its exact directory was removed. No remote provider, existing cluster, Stage 6B/6C execution, application change, dependency change, staging, commit, push or deployment occurred. Supabase administrative authority, pooler, external TLS and Data API isolation remain deferred to separately authorized hosted validation.

## Membership correction and local acceptance — 15 December 2026

**Local PASS, formal closure recommended.** The preceding FAIL, PARTIAL PASS and FAIL describe earlier source versions. This run changed only the membership logic in Step 1, the associated tests and documentation. The production script SHA-256 changed from `10A1411E1DE0982ED62BDBA1F48CAB70B05B9C66C6337388757B28CBA2E12E0C` to `23DA6E9831D57168FA046AB0868F9ACA1A663B0566EFA7E291F4E63BC8A01B09`.

### Reproduction and fix

The original default probe and `-OwnerMembershipOnly` both exited 1 on the original source. In ADMIN/INHERIT/SET order, a self-granted administrator row changed from 010 to 001. A pre-existing owner row 110 disappeared. The SQL itself had committed successfully. Both administrator fallbacks and the temporary owner path previously used the same unconditional option list, then owner cleanup revoked the membership.

```sql
-- Before
GRANT eterna_migrator TO %I WITH INHERIT FALSE, SET TRUE
REVOKE eterna_migrator FROM %I

-- After, FORMAT templates selected by the exact catalog key
GRANT eterna_migrator TO %I WITH SET TRUE GRANTED BY %I                 -- existing
GRANT eterna_migrator TO %I WITH INHERIT FALSE, SET TRUE GRANTED BY %I  -- new
GRANT eterna_migrator TO %I WITH SET FALSE GRANTED BY %I                -- restore owner
REVOKE eterna_migrator FROM %I GRANTED BY %I                            -- temporary new row only
```

Both caller guards skip changes when effective SET exists. Otherwise Step 1 requires ADMIN and pins a direct ADMIN holder with usable privileges via `pg_has_role(am.member, 'USAGE')`, preferring the caller then lowest OID. A membership path alone does not suffice. [PostgreSQL 16 GRANT](https://www.postgresql.org/docs/16/sql-grant.html) retains omitted options on an existing row and checks that the caller may attribute the grant to that holder. The caller retains verified SET. The old owner needs SET only for transfer. The adoption block snapshots that grantor's full row before mutation and checks exact restoration and removal of temporary effective SET before commit. No persistent tracking state or production fault hook was added.

### Focused live evidence

The final disposable SCRAM cluster used PostgreSQL 16.6 on 127.0.0.1 port 57102, run `595a0993c8b044219b0b8cf48cc2bf8a`. The probe checked data directory, port, address, database and user before writes. It used explicit psql parameters, `ON_ERROR_STOP=1`, and session authorization for restricted execution. The database owner `s6_admin` held CREATEROLE and CREATEDB without superuser. Adoption additionally granted SET to `s6_owner`. The harness captured roleid/member/grantor OIDs, names and all options, compared every unaffected row and checked effective authority. OIDs are specific to the run. The member OIDs were 16384 (administrator), 16385 (owner), 16386 (alternate grantor) and 10 (postgres).

| Administrator case | Before → after for the migrator grant | Result |
|---|---|---|
| Effective SET | 16415/16384/10 stayed 101 | No mutation |
| Same grantor, inheritance enabled | 16401/16384/16384 changed 010 → 011, postgres 100 unchanged | SET only |
| Same grantor, inheritance disabled | 16408/16384/16384 changed 000 → 001 | SET only |
| Different grantor or new incoming row | postgres 110 or 100 unchanged, new self-grant 001 | No added ADMIN or INHERIT |
| Multiple grantors | 16428 retained postgres 100 and alternate 010, added self 001 | Other rows unchanged |
| Usable inherited authority | 16444/16384/16386 added 001 | Actual grantor differs from caller |
| Inaccessible authority | Alternate holds 101 but caller cannot inherit or SET that role | Exit 3, no usable ADMIN grantor, snapshot unchanged |
| Defensive second fallback | 16460 self 010 → 011 and 16467 absent → 001 | Both passed with SET verified |

Normally the first guard satisfies the second. Disposable copies disabled SET on the existing row or removed the new grant immediately before block 8, asserted SET was absent and emitted `S6A_SECOND_REQUIRED`. Both executed the unchanged second fallback. The other successful cases ran unmodified production SQL.

| Old owner case | Catalog result after adoption and rerun |
|---|---|
| No row | 16475 temporary 001 removed |
| Original loss fixture | 16485/16385/16384 restored to 110 |
| Minimal row | 16526/16385/16384 stayed 000 |
| Effective SET | 16535/16385/16384 stayed 001, caller already had SET through owner |
| Different grantor | 16543/16385/10 stayed 010, temporary self-authorized grant removed |
| Multiple grantors | 16553 retained postgres 010 and administrator 110 |
| Caller can SET but cannot grant | Exit 3 at owner authority check, original snapshot unchanged |

All six authorized transfers and reruns ended with migrator schema ownership, no temporary database CREATE and the unrelated CREATE intact. Two additional outgoing membership fixtures (one per dedicated role) were rejected with exit 3 and identical snapshots. Fresh superuser and restricted provisioning passed all role attributes and database CREATE checks.

**Rollback.** Immediately after Step 1 line 393, disposable copies checked both temporary CREATE privileges, the administrator's 010 → 011, and the owner's absent → 001 or 110 → 111. Only then did they emit `S6A_GRANT_REACHED` and raise intentional `P6001`. Both psql exits were 3. Independent reconnects exactly matched original memberships, options, effective SET, attributes, owner and database ACL `{=Tc/s6_admin,s6_admin=CTc/s6_admin,s6_unrelated=C/s6_admin}`. The unmodified script then succeeded on both fixtures. Earlier superuser rollback evidence remains applicable.

**Adoption and runtime.** Steps 2 and 3 adopted five synthetic tables and the identity sequence from the old owner as postgres, then reran as migrator. All six owners matched. As `eterna_app`, Clients SELECT, contact INSERT/UPDATE and key INSERT/SELECT succeeded. DELETE on each application/key table and both history reads produced five expected 42501 denials. These minimal fixtures supplement the earlier actual EF migrations, two histories, full runtime matrix, PUBLIC TEMP variants, optional roles, default ACL and live Npgsql reuse/reset evidence. Those unchanged cases were not rerun.

### Validation and boundaries

- `& .\tests\integration\stage-6a-authority-probes.ps1 -OwnerMembershipOnly` exited 1 before correction and 0 after. The original owner row survived.
- `& .\tests\integration\stage-6a-authority-probes.ps1` exited 1 before correction. An intermediate harness parse error exited 1 before database startup and was corrected. Final exit 0 with 24 checks including identity, two fresh fixtures, 19 membership cases and two injected rollbacks. Object and runtime assertions ran inside the owner fixture.
- SDK 11.0.101, EF CLI 10.0.12. With process-only `DOTNET_CLI_TELEMETRY_OPTOUT=1`, `dotnet test tests/Eterna.Infrastructure.Tests/Eterna.Infrastructure.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~ProductionDatabaseSecurityTests --verbosity minimal -m:1` exited 0 twice, 11/11 static tests each, three NU1900 warnings and VSTEST_ARTIFACTS_DIRECTORY fallback. No opt-in test counted as live.
- `dotnet build Eterna.slnx --configuration Release --no-restore --verbosity minimal -m:1` exited 0 with six NU1900 warnings, zero errors and in-process MSBuild fallback. Vulnerability metadata and known advisories remain unresolved.
- `git diff --check` exited 0. Direct checks of the eight edited untracked files found no trailing whitespace, conflict markers or unexpected file endings. HEAD, the eight tracked Stage 4 changes and the 30 untracked paths remained unchanged. The index was empty of staged changes.
- Each started cluster was stopped by exact data directory and checked for listener closure. No run directories or instrumented copies remained. System-wide listener enumeration was denied. A separate check of the final loopback port returned ConnectionRefused.

No remaining local membership acceptance gap. The last full suite remains 217 passed and 1 failed, with the Web disposal exception at `DataProtectionKeyStoreWarmupHostedService.StopAsync` line 656 and earlier maintenance/shutdown failures assigned to Stage 6C. Hosted release remains blocked. Phase 7.3 still requires actual Supabase provisioning authority, server version, Supavisor session mode, TLS, Data API/PostgREST isolation and connectivity from MonsterASP. No remote infrastructure, Stage 6B or 6C work, deployment or Git write was performed.
