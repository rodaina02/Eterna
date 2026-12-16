---
name: eterna-architecture
description: Use when implementing or reviewing Eterna application code, project references, Razor Pages, EF Core persistence boundaries, or .NET dependency direction.
---

# Eterna architecture and implementation

1. Read root `AGENTS.md` and the nearest scoped instructions. Inspect the relevant project file and existing neighboring implementation before editing.
2. Preserve .NET 10, Razor Pages, EF Core 10, PostgreSQL/Npgsql, and the four-project Clean Architecture layout. Do not add a frontend framework or replace established patterns.
3. Keep Domain independent; Application depends on Domain and abstractions; Infrastructure implements those abstractions; Web owns HTTP, UI, hosting, assets, and composition.
4. Follow existing nullable, dependency injection, options, repository, migration, and Razor conventions. Keep secrets and environment-specific values out of source.
5. Preserve Production/Staging startup protections and avoid application startup migrations or seeding there.
6. Add focused regression coverage for authorized behavior changes. Run relevant tests and report exact commands and outcomes.

Canonical references: `Eterna.slnx`, project files, `docs/codex-onboarding.md`, and the scoped `AGENTS.md` files.
