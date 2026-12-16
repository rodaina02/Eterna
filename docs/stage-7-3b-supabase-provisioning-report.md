# Phase 7.3B — Supabase provisioning report

17 December 2026. **Status: preparation blocked at the project-creation gate.** The user formally approved and closed Phase 7.3A, and authorized Phase 7.3B subject to separate confirmation before project creation and again before remote SQL mutation. No Eterna project exists in the connected organization, and no remote database was queried or changed in this stage.

## Project proposal and capacity

The authenticated Supabase connector listed one organization, **Rodaina Moslem** (`cowplcnztkzzadzanlfh`), on the Free plan. It listed two active projects, `cudds-crm-dev` and `cudds-crm`, both unrelated to Eterna. Their databases were not inspected. Supabase's current [billing documentation](https://supabase.com/docs/guides/platform/billing-on-supabase) grants two active Free projects across organizations where a user is Owner or Administrator. The connected account therefore appears to have no available Free slot. A read-only connector cost quote returned $0/month for a project, but did not override or prove capacity; do not attempt creation on that basis. No existing project may be paused, deleted, transferred or upgraded for Eterna under this authorization.

Proposed dedicated project: `eterna` in **Rodaina Moslem**, Free only if a slot becomes available by separately authorized means. Current expected project charge on Free is $0/month, subject to the dashboard's final terms, quota and any add-ons; no paid plan or add-on is approved. **Region is not selected yet.** [Supabase regions](https://supabase.com/docs/guides/platform/regions) include London (`eu-west-2`) and Frankfurt (`eu-central-1`), and the project region cannot be changed later. Select after confirming the actual MonsterASP site region, latency and any data-location requirement. Frankfurt is a candidate if the host is in central Europe; London is a candidate if the host is in the UK. The regions of the unrelated projects do not establish Eterna's correct region.

**Gate B.1:** Obtain an available Free slot without altering the two unrelated projects, or seek a separately approved paid-plan decision. Confirm organization, exact region, actual dashboard cost and terms, then request explicit project-creation approval. If the operator creates it manually, verify its new project reference before any project-specific inspection. No project-creation call was made.

## Intended revision and SQL identities

Repository branch `chore/remove-docker-verification-workflow`, HEAD `69f69a7510ad30ed0e9d15c273d12412ba388fc3`. The accepted application and database implementation is still uncommitted in the working tree; HEAD alone does not identify its contents. Before remote execution, review a clean Git checkpoint and rehash the exact files. Current SHA-256 identities:

| File | SHA-256 |
|---|---|
| `database/production/01-roles-and-schemas.sql` | `23DA6E9831D57168FA046AB0868F9ACA1A663B0566EFA7E291F4E63BC8A01B09` |
| `database/production/02-application-permissions.sql` | `7DF658A47AB4C868338540C7E9EE3D5149237CC1C4160FA59E161826C5BBCA50` |
| `database/production/03-data-protection-permissions.sql` | `D6B4C7F0C6E46330AA2C93584813016FF9631523603EDFD6B6C0A8816DE24438` |

## Gates after project creation

**B.2 read-only compatibility:** Positively verify the new project reference and region, PostgreSQL version, database and owner identity, provisioning role attributes and memberships, effective CREATE authority, database and public-schema ACLs, relevant default ACLs, connection modes, backup capabilities, and Data API exposed schemas. Read-only catalog inspection cannot prove the role can carry out every mutation. If the project uses PostgreSQL other than validated local 16.6, assess version differences before execution. Do not inspect or change another project.

**B.3 connection and credentials:** Use dashboard-provided direct or session-pooler host, port and username; do not construct a pooler endpoint. [Supabase connection guidance](https://supabase.com/docs/guides/database/connecting-to-postgres) says direct is IPv6 unless an IPv4 add-on is active, while session mode is the IPv4 alternative. Use direct or session mode for reviewed migrations, not transaction pooling. Require TLS; prefer `VerifyFull` with the downloaded provider CA and verified hostname where Npgsql/provider behavior supports it. Configure unique `eterna_migrator` and `eterna_app` passwords in a protected operator session or secret store, never in source, chat or logs. The local `localhost:5432` development instance is excluded.

**B.4 separate remote-SQL approval:** Present the exact new project reference, region, server version, provisioner and known authority, connection mode, script hashes and execution order, expected role/schema/ownership/ACL effects, the database-wide impact of `REVOKE CREATE ON SCHEMA public FROM PUBLIC`, empty-project backup/recovery plan, transaction/rollback procedure and outstanding provider uncertainty. Request explicit authorization for that identified mutation batch. Connector availability and project creation do not authorize SQL.

**B.5 sequence after approval:** Run SQL 01 as the authorized provisioner; verify roles and restrictive defaults; set distinct role credentials securely; generate and review idempotent SQL for `EternaDbContext` and `DataProtectionKeyContext` with pinned SDK 10.0.405; run both as `eterna_migrator`; apply SQL 02 and 03 as their required owner/provisioner; verify owners, ACLs, histories, runtime permissions and Data API isolation before any application traffic. Use `ON_ERROR_STOP` or equivalent and positively verify connection target. Synthetic write probes belong in rollback-controlled transactions. Do not seed real clients or create fake Data Protection keys. The [database procedure](../database/production/README.md) and [deployment runbook](production-deployment-runbook.md) remain authoritative for detailed sequencing.

## Remaining boundary

Phase 7.3C still needs Supavisor custom-role authentication, external TLS, Npgsql pooling, PostgREST/Data API isolation and published Production-compatible app connectivity. Phase 7.3D covers MonsterASP. Phase 7.4 covers preview controls. Current Free backup and pause limits require review before any non-synthetic data. No purchase, remote SQL, application deployment, real data collection or email delivery was performed.
