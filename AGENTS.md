# Eterna repository instructions

## Product and architecture

- This is the existing Eterna .NET 10 solution: Razor Pages, Clean Architecture, EF Core 10, PostgreSQL/Npgsql, custom CSS, vanilla JavaScript, and GSAP. Preserve these choices and the established brand and motion system.
- The approved primary application host is MonsterASP.NET IIS; the initial Free tier is an evaluation target subject to its terms and must not be treated as production or commercial-use authorization. Supabase remains the preferred PostgreSQL provider pending validation. Docker support is optional and remains available for portability.
- Keep dependency direction: Domain has no project references; Application depends on Domain; Infrastructure depends on Application and Domain; Web composes the application and infrastructure. Put HTTP/UI in Web, persistence and external service adapters in Infrastructure, use-case contracts and logic in Application, and business rules in Domain.
- Read `docs/codex-onboarding.md` for the verified project baseline and roadmap. Existing operational documents remain canonical for their specific procedures.

## Safety and change control

- Inspect `git status` and diffs before editing. Preserve all existing user changes, including untracked files. Never stage, commit, push, merge, rebase, reset, clean, or switch branches unless the user explicitly authorizes it.
- Do not connect to, inspect, or mutate remote infrastructure or databases unless separately authorized. Never run production SQL during static review.
- Production and Staging must not auto-migrate or seed. Do not introduce ephemeral Data Protection fallback, weaken security, expose secrets, or broaden permissions for convenience.
- Treat onboarding/deployment stages as explicit approval boundaries. Read-only verification does not approve a stage. Stop at the authorized scope and report unresolved risks.
- Do not fabricate privacy/legal language, client outcomes, credentials, or validation evidence.

## Validation and reporting

- Prefer focused tests, then solution validation when relevant. Keep test databases isolated and never use production credentials. Do not claim browser/device, Docker runtime, database execution, or deployment validation unless it was actually performed.
- Report exact files, commands, results, limits, remaining blockers, and Git state. See scoped `AGENTS.md` files and `.agents/skills/*/SKILL.md` for focused workflows.
