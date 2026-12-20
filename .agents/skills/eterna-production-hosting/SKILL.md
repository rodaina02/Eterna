---
name: eterna-production-hosting
description: Use when reviewing Eterna MonsterASP IIS hosting, optional Docker packaging, ingress, environment configuration, secrets, health endpoints, release, or deployment procedures.
---

# Eterna production hosting and deployment

1. Read root and Web instructions plus `docs/production-deployment-runbook.md`. Establish the authorized scope before any external action.
2. MonsterASP.NET IIS is the approved primary application-hosting target. Treat Free as evaluation-only unless its current terms explicitly allow the intended use; Premium and every purchase require separate authorization. Supabase remains the preferred PostgreSQL target pending integration validation. MonsterASP PostgreSQL is only a conditional alternative.
3. Prefer a framework-dependent .NET 10 Release publish with the generated IIS `web.config`; verify provider runtime/hosting model/bitness and the actual published artifact during acceptance. Do not add provider paths, domains, or credentials to source. Docker remains optional portability support; it is not a MonsterASP deployment prerequisite.
4. Verify environment variable names against options/configuration binding. Keep secrets out of committed settings and logs. Production/Staging require validated PostgreSQL TLS, role separation, Data Protection certificate handling, and trusted ingress configuration.
5. Confirm `/health` and `/health/live` are dependency-independent liveness checks; `/health/ready` represents database and Data Protection readiness with sanitized responses. Treat IIS recycling, Free idle shutdown, startup/recovery, and background-service lifetime as separate hosted acceptance checks.
6. Do not create MonsterASP/Supabase resources, set provider secrets, deploy, or mutate remote services unless separately authorized. Do not call a publish successful IIS, Docker, database, or hosted-runtime verification.
7. Use local build/publish and optional Docker checks only when tooling exists. Report source compatibility, publish output, local IIS behavior, hosted preview, database, and deployment as distinct validation layers; leave provider-specific behavior pending when not tested.

Canonical references: `src/Eterna.Web/Eterna.Web.csproj`, `Program.cs`, `src/Eterna.Web/appsettings*.json`, `Dockerfile`, `.dockerignore`, `docs/production-deployment-runbook.md`, `docs/production-recovery-runbook.md`, `docs/stage-6-integration-validation-plan.md`, and `docs/codex-onboarding.md`. Revalidate MonsterASP's [Free terms](https://www.monsterasp.net/Terms/), [plan limits](https://www.monsterasp.net/Pricing/), [IIS/.NET support](https://help.monsterasp.net/getting-started/first-steps/supported-technologies), [PostgreSQL pooling](https://www.monsterasp.net/PostgreSQL-Hosting/), and help-center lifecycle/security details before hosted acceptance.
