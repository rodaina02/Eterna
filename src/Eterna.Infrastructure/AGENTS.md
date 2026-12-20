# Infrastructure guidance

- Infrastructure implements Application abstractions and owns EF Core contexts, migrations, Npgsql setup, repositories, email integration, and persistence configuration.
- Preserve shared `NpgsqlDataSource`, strict Production/Staging validation, and Development-only explicitly enabled initialization. Never introduce a second production pool or startup migration in Production/Staging.
- Keep application and Data Protection migration histories/schemas separate. Do not change permissions or provisioning SQL without explicit stage authorization.
- For Data Protection, preserve persistent encrypted key storage, certificate lifecycle, fail-closed validation, and readiness semantics. Do not mask corrupt key rings with replacement keys.
