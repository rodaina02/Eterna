# Eterna repository instructions

## Product and architecture

- This is the existing Eterna .NET 10 solution: Razor Pages, Clean Architecture, EF Core 10, PostgreSQL/Npgsql, custom CSS, vanilla JavaScript, and GSAP. Preserve these choices and the established brand and motion system.
- The approved primary application host is MonsterASP.NET IIS; the initial Free tier is an evaluation target subject to its terms and must not be treated as production or commercial-use authorization. Supabase remains the preferred PostgreSQL provider pending validation. Docker support is optional and remains available for portability.
- Keep dependency direction: Domain has no project references; Application depends on Domain; Infrastructure depends on Application and Domain; Web composes the application and infrastructure. Put HTTP/UI in Web, persistence and external service adapters in Infrastructure, use-case contracts and logic in Application, and business rules in Domain.
- Read `docs/codex-onboarding.md` for the verified project baseline and roadmap. Existing operational documents remain canonical for their specific procedures.

## Task scale and execution

- Read the current checkpoint at the top of `docs/codex-onboarding.md` first. Inspect only affected files and dependencies, and load relevant project skills when needed. Reuse accepted architecture, infrastructure evidence, and integration scripts. Do not reread unchanged configuration or repeat accepted provisioning, connectivity, or other checks unless a relevant assumption or dependency changed.
- **Routine:** frontend, styling, content, animation, ordinary documentation, and isolated application features. Implement directly within the approved scope; use targeted inspection and tests and a compact report. Avoid unnecessary planning and approval cycles.
- **Elevated:** database integration, application configuration, email, CMS, contact workflows, and release preparation. Inspect affected dependencies, run focused integration tests, preserve approved contracts, and escalate material scope changes.
- **Critical:** production infrastructure, database permissions, secrets, migrations, security configuration, and deployments. Require explicit authorization, positive target verification, a recovery or rollback plan, controlled validation, and detailed evidence in the canonical stage report.
- Use targeted tests during implementation and comprehensive tests at meaningful acceptance gates. Filter routine command output, reuse existing probes, and avoid unnecessary parallel agents. Stop repetitive troubleshooting when it yields no new evidence. Avoid speculative refactoring and unrelated improvements. Preserve uncommitted work.
- These categories guide effort; they never override the safety, security, stage, or scoped instructions below. Preserve secret and certificate custody, least privilege, TLS verification, authentication and authorization, migration integrity, contact security, environment separation, deployment and rollback safety, accessibility and reduced motion, and functional and performance acceptance.

## Safety and change control

- Inspect `git status` and diffs before editing. Preserve all existing user changes, including untracked files. Never stage, commit, push, merge, rebase, reset, clean, or switch branches unless the user explicitly authorizes it.
- Do not connect to, inspect, or mutate remote infrastructure or databases unless separately authorized. Never run production SQL during static review.
- Production and Staging must not auto-migrate or seed. Do not introduce ephemeral Data Protection fallback, weaken security, expose secrets, or broaden permissions for convenience.
- Treat onboarding/deployment stages as explicit approval boundaries. Read-only verification does not approve a stage. Stop at the authorized scope and report unresolved risks.
- Do not fabricate privacy/legal language, client outcomes, credentials, or validation evidence.

## Validation and reporting

- Prefer focused tests, then solution validation when relevant. Keep test databases isolated and never use production credentials. Do not claim browser/device, Docker runtime, database execution, or deployment validation unless it was actually performed.
- Report exact files, commands, results, limits, remaining blockers, and Git state. See scoped `AGENTS.md` files and `.agents/skills/*/SKILL.md` for focused workflows.
- For routine and elevated work, use a compact `Implementation Report` with `Task`, `Status` (Complete/Partial/Blocked), and `Baseline` (branch and commit), followed by `Changes`, `Verification`, `Risks and Deviations`, and `Next Step` sections. Include relevant files, tests and results, acceptance criteria, open approvals, the exact next task, and whether the checkpoint was updated. Reserve comprehensive reports for major security, infrastructure, database migration, and release milestones. Keep detailed evidence in their canonical reports.
- Update only documents materially affected by a task. Refresh the onboarding checkpoint after meaningful milestones, and recommend a fresh conversation after a completed phase rather than after each implementation task.
