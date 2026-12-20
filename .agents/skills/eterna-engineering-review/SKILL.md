---
name: eterna-engineering-review
description: Use for Eterna read-only audits, source verification, deployment stage review, Git change control, security findings, or acceptance reports.
---

# Eterna engineering review and change control

1. Read root instructions and `docs/codex-onboarding.md`; inspect branch, HEAD, staged/unstaged diff, and untracked files before analysis.
2. Separate repository evidence from historical reports and assumptions. Trace claims to current source, tests, migrations, or documentation.
3. Respect stage authorization. Static review does not authorize SQL execution, remote changes, deployment, or implementation work. Do not self-approve a stage.
4. Preserve unrelated working-tree state. Never stage, commit, push, merge, rebase, reset, clean, or switch branches without explicit user authorization.
5. For security-sensitive review, explain likely impact and evidence boundary. Avoid exposing secrets. Do not weaken protections to remove an observed blocker.
6. Report scope, initial Git state, confirmed findings, inconsistencies, exact changed files, commands/results, remaining risks, and the exact next authorized step.

Canonical references: root/scoped `AGENTS.md`, project onboarding, Stage 5 SQL/runbooks, and the CI workflow.
