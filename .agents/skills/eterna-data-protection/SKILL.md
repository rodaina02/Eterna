---
name: eterna-data-protection
description: Use when changing or reviewing Eterna persistent ASP.NET Core Data Protection keys, certificates, key-store initialization, rotation, readiness, maintenance, or recovery.
---

# Eterna Data Protection and recovery

1. Read `src/Eterna.Web/AGENTS.md`, `src/Eterna.Infrastructure/AGENTS.md`, and the production recovery runbook.
2. Preserve the split: Infrastructure owns the key context and its separate migration history; Web owns configuration, certificate loading, warmup, lifecycle, and operational readiness.
3. Preserve the stable application name, database persistence outside Development, RSA certificate encryption, previous-certificate decryption, and Development's ephemeral default.
4. Fail closed for absent, malformed, undecryptable, corrupt, or invalid persisted key rings. Never conceal failures by silently replacing keys or falling back to ephemeral storage in Production/Staging.
5. Keep initialization, recovery, and maintenance serialized and represented in readiness state. A database ping alone cannot clear maintenance or key-ring failure. Preserve bounded retry/maintenance intervals and graceful shutdown.
6. Review recovery and rotation for cookie/token continuity and certificate-retention needs. Do not delete old keys or certificates without an approved recovery plan.
7. Distinguish unit-level state-machine tests from multi-replica/database validation. The empty-store concurrent initialization limitation remains until proven otherwise.

Canonical references: `DataProtectionExtensions.cs`, `DataProtectionOptions.cs`, `DataProtectionCertificateLoader.cs`, `DataProtectionKeyStoreWarmup.cs`, key context/migrations, Stage 4 documentation, and `docs/production-recovery-runbook.md`.
