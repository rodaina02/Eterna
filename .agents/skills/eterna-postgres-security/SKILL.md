---
name: eterna-postgres-security
description: Use for Eterna PostgreSQL roles, schemas, EF migrations, permissions, Supabase Data API exposure, provisioning SQL, or database security reviews.
---

# Eterna PostgreSQL security and migrations

1. Read `database/AGENTS.md` and the Stage 5 documentation before reviewing or editing SQL. Identify whether the task authorizes static review or actual execution.
2. Verify identifiers against EF Core model configuration and migrations. Review the `public` application objects and the `data_protection` schema/history independently.
3. Model `postgres` (provisioning), `eterna_migrator` (temporary migration/ownership work), and `eterna_app` (runtime) separately. Check effective privileges and memberships, including `SET ROLE`; `NOINHERIT` alone does not prevent role switching.
4. Check database CONNECT/CREATE/TEMP, schema USAGE/CREATE, ownership, table/sequence grants, migration history restrictions, PUBLIC privileges, and default privileges. Explain global effects of any PUBLIC revocation.
5. Review each ownership transfer against PostgreSQL authorization rules and ensure temporary privileges are transactionally rolled back on failure. Static tests are not PostgreSQL execution evidence.
6. Do not connect to remote infrastructure or execute SQL without explicit authorization. Do not broaden grants to make a script pass.
7. Report exact findings, affected roles, proof source, and unresolved runtime-validation questions.

Canonical references: `database/production/README.md`, numbered SQL scripts, `docs/stage-5-supabase-production-setup.md`, EF migrations, and `docs/codex-onboarding.md`.
