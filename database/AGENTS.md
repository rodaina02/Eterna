# Database provisioning guidance

- Provisioning scripts affect shared database roles and schemas. Treat them as privileged operational procedures, not ordinary application migrations.
- During static review, inspect effective privileges, role membership and `SET ROLE` paths, transaction boundaries, rollback behavior, ownership transfer requirements, PUBLIC privileges, and exact identifiers from EF migrations.
- Do not execute provisioning scripts or connect to Supabase/remote PostgreSQL without explicit authorization. PostgreSQL behavior must not be inferred solely from text-based tests.
- Explain global privilege changes and their effect on other roles. Preserve least privilege and the separation between administrative, migrator, and runtime roles.
