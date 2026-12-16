---
name: eterna-testing-acceptance
description: Use when selecting or running Eterna unit, integration, regression, browser, container, database, or release acceptance validation.
---

# Eterna testing and acceptance

1. Read `tests/AGENTS.md` and inspect test project dependencies to understand which tests are isolated and which require external services.
2. Run the narrowest relevant tests first, then solution validation when appropriate. Use a local isolated test database only when the test truly requires PostgreSQL.
3. Never use production credentials or run tests against a shared remote database. Never assume a fake, in-memory provider models PostgreSQL permission or migration behavior.
4. Separate evidence: unit tests, integration tests, browser emulation, physical-device checks, Docker build, Docker runtime, and deployment are different acceptance layers.
5. Do not add/run tests unless requested or needed for an authorized implementation; do not claim commands passed unless they completed successfully.
6. Report command, configuration, test count/result, environment, and any startup/tooling failure. If validation is blocked before project code executes, say so.

Canonical references: test projects, `.github/workflows/ci.yml`, relevant runbooks, and `docs/codex-onboarding.md`.
