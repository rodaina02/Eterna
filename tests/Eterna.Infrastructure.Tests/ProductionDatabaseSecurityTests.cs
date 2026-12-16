using System.Text.RegularExpressions;

namespace Eterna.Infrastructure.Tests;

/// <summary>
/// Static security verification for Stage 5 production SQL provisioning scripts and runbooks.
/// Note: Static assertions enforce repository invariants and do NOT substitute for live
/// PostgreSQL 16 permission validation; see the separate Stage 6A integration evidence.
/// </summary>
public sealed class ProductionDatabaseSecurityTests
{
    private static string RepoRoot => FindRepositoryRoot();

    [Fact]
    public void Required_stage_5_sql_scripts_and_documentation_exist()
    {
        var requiredFiles = new[]
        {
            "database/production/README.md",
            "database/production/01-roles-and-schemas.sql",
            "database/production/02-application-permissions.sql",
            "database/production/03-data-protection-permissions.sql",
            "docs/stage-5-supabase-production-setup.md",
            "docs/production-deployment-runbook.md",
            "docs/production-recovery-runbook.md"
        };

        foreach (var relativePath in requiredFiles)
        {
            var fullPath = Path.Combine(RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(fullPath), $"Expected Stage 5 artifact missing: {relativePath}");
            Assert.False(string.IsNullOrWhiteSpace(File.ReadAllText(fullPath)), $"Expected Stage 5 artifact is empty: {relativePath}");
        }
    }

    [Fact]
    public void Sql_scripts_and_docs_contain_no_embedded_passwords_keys_or_live_credentials()
    {
        var filesToScan = new[]
        {
            "database/production/README.md",
            "database/production/01-roles-and-schemas.sql",
            "database/production/02-application-permissions.sql",
            "database/production/03-data-protection-permissions.sql",
            "docs/stage-5-supabase-production-setup.md",
            "docs/production-deployment-runbook.md",
            "docs/production-recovery-runbook.md"
        };

        foreach (var relativePath in filesToScan)
        {
            var content = ReadRepoFile(relativePath);

            // Never embed PEM private keys or live Resend/Supabase secret tokens.
            Assert.DoesNotContain("-----BEGIN", content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("re_", content, StringComparison.Ordinal);
            Assert.DoesNotContain("sbp_", content, StringComparison.Ordinal);
            Assert.DoesNotContain("eyJhbGciOi", content, StringComparison.Ordinal);

            // In executable SQL scripts, never execute PASSWORD '...' statements outside comments.
            if (relativePath.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
            {
                var uncommentedSql = StripSqlComments(content);
                Assert.DoesNotMatch(
                    new Regex(@"\bPASSWORD\s+'[^']*'", RegexOptions.IgnoreCase),
                    uncommentedSql);
            }
        }
    }

    [Fact]
    public void Roles_script_enforces_least_privilege_attributes_and_explicit_transactions()
    {
        var sql = StripSqlComments(ReadRepoFile("database/production/01-roles-and-schemas.sql"));

        Assert.Contains("BEGIN;", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("COMMIT;", sql, StringComparison.OrdinalIgnoreCase);

        // Fresh roles use PostgreSQL's false defaults for restricted attributes.
        // Existing roles are altered only after authority checks and only for attributes
        // that differ, so a CREATEROLE administrator never submits unnecessary options
        // such as NOSUPERUSER to PostgreSQL.
        Assert.Contains("FOREACH target_name IN ARRAY ARRAY['eterna_migrator', 'eterna_app']", sql, StringComparison.Ordinal);
        Assert.Contains("CREATE ROLE %I WITH LOGIN NOINHERIT", sql, StringComparison.Ordinal);
        Assert.DoesNotMatch(new Regex(@"CREATE\s+ROLE\s+%I\s+WITH[^;]*\b(NOSUPERUSER|NOCREATEDB|NOCREATEROLE|NOREPLICATION|NOBYPASSRLS)\b", RegexOptions.IgnoreCase), sql);
        var roleHardening = Regex.Match(
            ReadRepoFile("database/production/01-roles-and-schemas.sql"),
            @"-- 2\. Create or authority-aware harden both dedicated roles\.(?<body>[\s\S]*?)-- 4\. Reject every outgoing role membership",
            RegexOptions.IgnoreCase);
        Assert.True(roleHardening.Success, "Expected a single bounded role-hardening block before membership checks.");
        var hardeningBody = StripSqlComments(roleHardening.Groups["body"].Value);
        Assert.Contains("IF NOT caller_role.rolsuper THEN", hardeningBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("IF target_role.rolsuper THEN", hardeningBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("IF target_role.rolreplication THEN", hardeningBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("pg_has_role(current_user, target_name, 'MEMBER WITH ADMIN OPTION')", hardeningBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("target_role.rolcreatedb AND NOT caller_role.rolcreatedb", hardeningBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("target_role.rolbypassrls AND NOT caller_role.rolbypassrls", hardeningBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("IF NOT target_role.rolcanlogin", hardeningBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("IF target_role.rolsuper", hardeningBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("IF target_role.rolcreatedb", hardeningBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("IF target_role.rolcreaterole", hardeningBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("IF target_role.rolinherit", hardeningBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("IF target_role.rolreplication", hardeningBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("IF target_role.rolbypassrls", hardeningBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ALTER ROLE %I WITH %s", hardeningBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("IF cardinality(alter_options) > 0", hardeningBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Post-hardening verification failed", hardeningBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(new Regex(@"ALTER\s+ROLE\s+[^;]*\bNOSUPERUSER\b", RegexOptions.IgnoreCase), hardeningBody);

        // Both dedicated roles reject every outgoing membership. Incoming administrator
        // membership is distinct because the catalog query filters member_r (not roleid).
        Assert.Contains("pg_auth_members", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("WHERE member_r.rolname = 'eterna_app'", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("WHERE member_r.rolname = 'eterna_migrator'", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("has outgoing membership(s)", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(new Regex(@"REVOKE\s+eterna_migrator\s+FROM\s+eterna_app\b", RegexOptions.IgnoreCase), sql);
        Assert.DoesNotMatch(new Regex(@"pg_has_role\s*\([^;]*?,\s*'ADMIN'\s*\)", RegexOptions.IgnoreCase), sql);

        // Direct CREATE/TEMPORARY grants are revoked from both Eterna identities.
        // Effective CREATE is prohibited, while effective TEMP inherited from PUBLIC is allowed.
        Assert.Matches(new Regex(@"REVOKE\s+ALL\s+ON\s+DATABASE\s+%I\s+FROM\s+eterna_app", RegexOptions.IgnoreCase), sql);
        Assert.Matches(new Regex(@"REVOKE\s+CREATE,\s*TEMPORARY\s+ON\s+DATABASE\s+%I\s+FROM\s+eterna_migrator", RegexOptions.IgnoreCase), sql);
        Assert.Contains("REVOKE ALL ON DATABASE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("has_database_privilege('eterna_app'", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("has_database_privilege('eterna_migrator'", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("pg_has_role(schema_owner, 'eterna_migrator', 'SET')", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("GRANT eterna_migrator TO %I WITH INHERIT FALSE, SET TRUE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SET LOCAL ROLE %I", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("REVOKE eterna_migrator FROM %I", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("has_database_privilege(schema_owner, db_name, 'CREATE')", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("GRANT CREATE ON DATABASE %I TO %I", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("REVOKE CREATE ON DATABASE %I FROM %I", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Temporary owner-to-migrator SET membership", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(new Regex(@"has_database_privilege\s*\(\s*'eterna_(app|migrator)'\s*,[^,]+,\s*'(TEMP|TEMPORARY)'", RegexOptions.IgnoreCase), sql);
        Assert.DoesNotMatch(new Regex(@"REVOKE\s+[^;]*ON\s+DATABASE\s+[^;]*FROM\s+PUBLIC\b", RegexOptions.IgnoreCase), sql);
        Assert.DoesNotMatch(new Regex(@"GRANT\s+(TEMP|TEMPORARY)\s+ON\s+DATABASE\s+[^;]*\bTO\s+eterna_(app|migrator)\b", RegexOptions.IgnoreCase), sql);

        // Runtime role must never receive CREATE on public or data_protection, nor membership in migrator.
        Assert.Contains("REVOKE CREATE ON SCHEMA public FROM eterna_app;", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(new Regex(@"GRANT\s+[^;]*\bCREATE\b[^;]*\bTO\s+eterna_app\b", RegexOptions.IgnoreCase), sql);
        Assert.DoesNotMatch(new Regex(@"GRANT\s+eterna_migrator\s+TO\s+eterna_app\b", RegexOptions.IgnoreCase), sql);
        Assert.DoesNotMatch(new Regex(@"\bOWNER\s+TO\s+eterna_app\b", RegexOptions.IgnoreCase), sql);
        Assert.Matches(
            new Regex(@"SET\s+LOCAL\s+ROLE\s+eterna_migrator;\s*REVOKE\s+ALL\s+ON\s+SCHEMA\s+data_protection\s+FROM\s+PUBLIC;[\s\S]*?GRANT\s+USAGE\s+ON\s+SCHEMA\s+data_protection\s+TO\s+eterna_app;\s*RESET\s+ROLE;", RegexOptions.IgnoreCase),
            sql);

        // Intentional global hardening on schema public (documented policy — not limited to Eterna roles).
        Assert.Contains("REVOKE CREATE ON SCHEMA public FROM PUBLIC;", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Both_admin_fallbacks_pin_a_usable_grantor_and_only_enable_set_on_existing_rows()
    {
        var sql = StripSqlComments(ReadRepoFile("database/production/01-roles-and-schemas.sql"));
        var blocks = sql.Split("DO $$").Where(b => b.Contains("SELECT am.member INTO grantor_oid")).ToArray();
        Assert.Equal(2, blocks.Length);
        foreach (var block in blocks)
        {
            var caller = Regex.Replace(block.Split("IF NOT EXISTS (SELECT 1 FROM pg_namespace")[0], @"\s+", " ");
            Assert.Contains("WHERE am.roleid = 'eterna_migrator'::regrole AND am.admin_option AND pg_has_role(am.member, 'USAGE')", caller);
            Assert.Matches(@"NOT pg_has_role\(current_user, 'eterna_migrator', 'SET'\) THEN IF pg_has_role\(current_user, 'eterna_migrator', 'MEMBER WITH ADMIN OPTION'\) THEN IF grantor_oid IS NULL THEN RAISE EXCEPTION", caller);
            Assert.Contains("IF EXISTS ( SELECT 1 FROM pg_auth_members am WHERE am.roleid = 'eterna_migrator'::regrole " +
                "AND am.member = (SELECT oid FROM pg_roles WHERE rolname = current_user) AND am.grantor = grantor_oid ) THEN " +
                "EXECUTE FORMAT('GRANT eterna_migrator TO %I WITH SET TRUE GRANTED BY %I', current_user, pg_get_userbyid(grantor_oid)); " +
                "ELSE EXECUTE FORMAT('GRANT eterna_migrator TO %I WITH INHERIT FALSE, SET TRUE GRANTED BY %I', current_user, pg_get_userbyid(grantor_oid)); " +
                "END IF; ELSE RAISE EXCEPTION", caller);
            Assert.Matches(@"END IF; END IF; IF NOT (?:COALESCE\(is_super, FALSE\) AND NOT )?pg_has_role\(current_user, 'eterna_migrator', 'SET'\) THEN RAISE EXCEPTION", caller);
        }
    }

    [Fact]
    public void Owner_adoption_restores_the_original_grant_and_revokes_only_new_rows()
    {
        var sql = Regex.Replace(StripSqlComments(ReadRepoFile("database/production/01-roles-and-schemas.sql")), @"\s+", " ");
        var adoption = sql[sql.IndexOf("IF schema_owner IS DISTINCT", StringComparison.Ordinal)..];
        const string key = " FROM pg_auth_members am WHERE am.roleid = 'eterna_migrator'::regrole AND am.member = owner_oid AND am.grantor = grantor_oid;";
        Assert.Contains("IF NOT pg_has_role(schema_owner, 'eterna_migrator', 'SET') THEN IF grantor_oid IS NULL OR NOT pg_has_role(current_user, 'eterna_migrator', 'MEMBER WITH ADMIN OPTION') THEN RAISE EXCEPTION", adoption);
        Assert.Contains("SELECT am.* INTO original_grant" + key +
            " IF FOUND THEN EXECUTE FORMAT('GRANT eterna_migrator TO %I WITH SET TRUE GRANTED BY %I', schema_owner, pg_get_userbyid(grantor_oid)); " +
            "ELSE EXECUTE FORMAT('GRANT eterna_migrator TO %I WITH INHERIT FALSE, SET TRUE GRANTED BY %I', schema_owner, pg_get_userbyid(grantor_oid)); " +
            "END IF; owner_set_changed := TRUE; IF NOT pg_has_role(schema_owner, 'eterna_migrator', 'SET') THEN RAISE EXCEPTION", adoption);
        var cleanup = adoption[adoption.IndexOf("REVOKE CREATE ON DATABASE %I FROM eterna_migrator", StringComparison.Ordinal)..];
        Assert.Single(Regex.Matches(sql, "REVOKE eterna_migrator FROM"));
        Assert.Contains("IF owner_set_changed THEN IF original_grant.roleid IS NULL THEN " +
            "EXECUTE FORMAT('REVOKE eterna_migrator FROM %I GRANTED BY %I', schema_owner, pg_get_userbyid(grantor_oid)); " +
            "ELSE EXECUTE FORMAT('GRANT eterna_migrator TO %I WITH SET FALSE GRANTED BY %I', schema_owner, pg_get_userbyid(grantor_oid)); END IF; " +
            "SELECT am.* INTO restored_grant" + key +
            " IF restored_grant IS DISTINCT FROM original_grant OR pg_has_role(schema_owner, 'eterna_migrator', 'SET') THEN RAISE EXCEPTION", cleanup);
    }

    [Fact]
    public void Schema_ownership_adoption_uses_temporary_database_create_grant_revocation_and_permanent_denials()
    {
        var rolesSql = StripSqlComments(ReadRepoFile("database/production/01-roles-and-schemas.sql"));
        var dpSql = StripSqlComments(ReadRepoFile("database/production/03-data-protection-permissions.sql"));
        var appSql = StripSqlComments(ReadRepoFile("database/production/02-application-permissions.sql"));

        foreach (var sql in new[] { rolesSql, dpSql })
        {
            // Temporary database CREATE only for ALTER SCHEMA adoption (grant → ALTER SCHEMA → revoke ordering).
            Assert.Matches(
                new Regex(@"GRANT\s+CREATE\s+ON\s+DATABASE\s+%I\s+TO\s+eterna_migrator[\s\S]*?ALTER\s+SCHEMA\s+data_protection\s+OWNER\s+TO\s+eterna_migrator[\s\S]*?REVOKE\s+CREATE\s+ON\s+DATABASE\s+%I\s+FROM\s+eterna_migrator", RegexOptions.IgnoreCase),
                sql);
            Assert.Contains("has_database_privilege('eterna_migrator'", sql, StringComparison.OrdinalIgnoreCase);
        }

        // Table adoption must not rely on temporary database CREATE (schema CREATE differs from schema OWNER rules).
        Assert.DoesNotMatch(new Regex(@"GRANT\s+CREATE\s+ON\s+DATABASE\b", RegexOptions.IgnoreCase), appSql);
        Assert.Contains("ALTER TABLE", appSql, StringComparison.OrdinalIgnoreCase);

        // Runtime role must never receive database CREATE or TEMPORARY grants.
        foreach (var sql in new[] { rolesSql, appSql, dpSql })
        {
            Assert.DoesNotMatch(new Regex(@"GRANT\s+[^;]*\bCREATE\b[^;]*\bON\s+DATABASE\b[^;]*\bTO\s+eterna_app\b", RegexOptions.IgnoreCase), sql);
            Assert.DoesNotMatch(new Regex(@"GRANT\s+[^;]*\bTEMPORARY\b[^;]*\bON\s+DATABASE\b[^;]*\bTO\s+eterna_app\b", RegexOptions.IgnoreCase), sql);
            Assert.DoesNotMatch(new Regex(@"GRANT\s+(TEMP|TEMPORARY)\s+ON\s+DATABASE\s+[^;]*\bTO\s+eterna_migrator\b", RegexOptions.IgnoreCase), sql);
            Assert.DoesNotMatch(new Regex(@"REVOKE\s+[^;]*\b(TEMP|TEMPORARY)\b[^;]*ON\s+DATABASE\s+[^;]*FROM\s+PUBLIC\b", RegexOptions.IgnoreCase), sql);
        }

        var setupDoc = ReadRepoFile("docs/stage-5-supabase-production-setup.md");
        var deploymentDoc = ReadRepoFile("docs/production-deployment-runbook.md");
        var readme = ReadRepoFile("database/production/README.md");
        Assert.Contains("temporary", setupDoc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("REVOKE CREATE ON SCHEMA public FROM PUBLIC", setupDoc, StringComparison.Ordinal);
        Assert.Contains("global hardening", readme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ALTER TABLE", setupDoc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ALTER SCHEMA", setupDoc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("`TEMPORARY` inherited through `PUBLIC` is permitted", setupDoc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("before migrations", setupDoc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("PUBLIC database ACLs", deploymentDoc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("neither Eterna role may be a member", readme, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Permission_scripts_validate_ownership_transfer_authority_and_effective_privileges()
    {
        var appSql = StripSqlComments(ReadRepoFile("database/production/02-application-permissions.sql"));
        var dpSql = StripSqlComments(ReadRepoFile("database/production/03-data-protection-permissions.sql"));

        // Application tables: authority via current_owner (ALTER TABLE ... OWNER TO).
        Assert.Contains("pg_has_role(current_user, current_owner, 'SET')", appSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("pg_has_role(current_user, 'eterna_migrator', 'SET')", appSql, StringComparison.OrdinalIgnoreCase);

        // data_protection schema: authority via schema_owner (ALTER SCHEMA ... OWNER TO).
        Assert.Contains("pg_has_role(current_user, schema_owner, 'SET')", dpSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("pg_has_role(current_user, 'eterna_migrator', 'SET')", dpSql, StringComparison.OrdinalIgnoreCase);

        foreach (var sql in new[] { appSql, dpSql })
        {

            // Must use structured default ACL inspection, including global defaults.
            Assert.Contains("pg_default_acl", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("aclexplode(d.defaclacl)", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("d.defaclnamespace = 0", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("d.defaclobjtype IN ('r', 'S')", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("acl.grantee = 0", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("'eterna_app'", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("'anon', 'authenticated'", sql, StringComparison.OrdinalIgnoreCase);

            // Must verify effective privileges post-grant using PostgreSQL privilege functions.
            Assert.Contains("has_schema_privilege('eterna_app'", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("has_table_privilege('eterna_app'", sql, StringComparison.OrdinalIgnoreCase);

            // Must never transfer ownership to eterna_app.
            Assert.DoesNotMatch(new Regex(@"\bOWNER\s+TO\s+eterna_app\b", RegexOptions.IgnoreCase), sql);
        }

        // Runbooks must explicitly document fresh provisioning vs. existing database adoption.
        var setupDoc = ReadRepoFile("docs/stage-5-supabase-production-setup.md");
        var readme = ReadRepoFile("database/production/README.md");
        Assert.Contains("Fresh database", setupDoc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Existing database adoption", setupDoc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("pg_auth_members", setupDoc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Existing Database Adoption", readme, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Pre_migration_script_hardens_migrator_table_and_sequence_defaults_structurally()
    {
        var sql = StripSqlComments(ReadRepoFile("database/production/01-roles-and-schemas.sql"));
        var appSql = StripSqlComments(ReadRepoFile("database/production/02-application-permissions.sql"));
        var dpSql = StripSqlComments(ReadRepoFile("database/production/03-data-protection-permissions.sql"));
        var setupDoc = ReadRepoFile("docs/stage-5-supabase-production-setup.md");

        var hardeningIndex = sql.IndexOf("ALTER DEFAULT PRIVILEGES FOR ROLE eterna_migrator", StringComparison.OrdinalIgnoreCase);
        var commitIndex = sql.LastIndexOf("COMMIT;", StringComparison.OrdinalIgnoreCase);
        Assert.True(hardeningIndex >= 0 && hardeningIndex < commitIndex);
        Assert.Contains("SET LOCAL ROLE eterna_migrator", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ON TABLES FROM PUBLIC", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ON SEQUENCES FROM PUBLIC", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ON TABLES FROM eterna_app", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ON SEQUENCES FROM eterna_app", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("aclexplode(d.defaclacl)", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("d.defaclnamespace = 0", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("d.defaclobjtype IN ('r', 'S')", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("acl.grantee = 0", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("'anon', 'authenticated'", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("'public', 'data_protection'", sql, StringComparison.OrdinalIgnoreCase);

        foreach (var postMigrationSql in new[] { appSql, dpSql })
        {
            Assert.Contains("aclexplode(d.defaclacl)", postMigrationSql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("d.defaclnamespace = 0", postMigrationSql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("d.defaclobjtype IN ('r', 'S')", postMigrationSql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("acl.grantee = 0", postMigrationSql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("array_to_string(d.defaclacl)", postMigrationSql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotMatch(new Regex(@"has_database_privilege\s*\(\s*'eterna_(app|migrator)'\s*,[^,]+,\s*'(TEMP|TEMPORARY)'", RegexOptions.IgnoreCase), postMigrationSql);
        }

        Assert.Contains("before migrations", setupDoc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Stage 6", setupDoc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("with that PUBLIC privilege absent", setupDoc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("direct non-privileged", setupDoc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("`SET` disabled", setupDoc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("authorized administrator as a member", setupDoc, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Application_permissions_script_grants_exact_runtime_dml_and_blocks_postgrest_roles()
    {
        var sql = StripSqlComments(ReadRepoFile("database/production/02-application-permissions.sql"));

        Assert.Contains("BEGIN;", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("COMMIT;", sql, StringComparison.OrdinalIgnoreCase);

        // Exact runtime grants: Clients is read-only; ContactSubmissions has SELECT, INSERT, UPDATE only.
        Assert.Contains("GRANT SELECT ON TABLE public.\"Clients\" TO eterna_app;", sql, StringComparison.Ordinal);
        Assert.Contains("GRANT SELECT, INSERT, UPDATE ON TABLE public.\"ContactSubmissions\" TO eterna_app;", sql, StringComparison.Ordinal);

        // Runtime role must never receive DELETE, TRUNCATE, ALL, or __EFMigrationsHistory grants.
        Assert.DoesNotMatch(new Regex(@"GRANT\s+ALL\b", RegexOptions.IgnoreCase), sql);
        Assert.DoesNotMatch(new Regex(@"GRANT\s+[^;]*\b(DELETE|TRUNCATE|CREATE)\b[^;]*\bTO\s+eterna_app\b", RegexOptions.IgnoreCase), sql);
        Assert.DoesNotMatch(new Regex(@"GRANT\s+[^;]*__EFMigrationsHistory[^;]*\bTO\s+eterna_app\b", RegexOptions.IgnoreCase), sql);

        // Must revoke access from PUBLIC, anon, and authenticated.
        Assert.Contains("REVOKE ALL ON TABLE public.\"Clients\" FROM PUBLIC, eterna_app;", sql, StringComparison.Ordinal);
        Assert.Contains("REVOKE ALL ON TABLE public.\"ContactSubmissions\" FROM PUBLIC, eterna_app;", sql, StringComparison.Ordinal);
        Assert.Contains("REVOKE ALL ON TABLE public.\"__EFMigrationsHistory\" FROM PUBLIC, eterna_app;", sql, StringComparison.Ordinal);
        Assert.Contains("REVOKE ALL ON TABLE public.\"Clients\" FROM anon", sql, StringComparison.Ordinal);
        Assert.Contains("REVOKE ALL ON TABLE public.\"ContactSubmissions\" FROM authenticated", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Data_protection_permissions_script_enforces_append_only_runtime_access_and_postgrest_isolation()
    {
        var sql = StripSqlComments(ReadRepoFile("database/production/03-data-protection-permissions.sql"));

        Assert.Contains("BEGIN;", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("COMMIT;", sql, StringComparison.OrdinalIgnoreCase);

        // Exact append-only runtime grants: USAGE on schema, SELECT + INSERT on DataProtectionKeys, USAGE + SELECT on Id sequence.
        Assert.Contains("GRANT USAGE ON SCHEMA data_protection TO eterna_app;", sql, StringComparison.Ordinal);
        Assert.Contains("GRANT SELECT, INSERT ON TABLE data_protection.\"DataProtectionKeys\" TO eterna_app;", sql, StringComparison.Ordinal);
        Assert.Contains("GRANT USAGE, SELECT ON SEQUENCE %s TO eterna_app", sql, StringComparison.Ordinal);

        // Runtime role must never receive UPDATE, DELETE, TRUNCATE, CREATE, ALL, or __EFMigrationsHistory grants on data_protection.
        Assert.DoesNotMatch(new Regex(@"GRANT\s+ALL\b", RegexOptions.IgnoreCase), sql);
        Assert.DoesNotMatch(new Regex(@"GRANT\s+[^;]*\b(UPDATE|DELETE|TRUNCATE|CREATE)\b[^;]*\bTO\s+eterna_app\b", RegexOptions.IgnoreCase), sql);
        Assert.DoesNotMatch(new Regex(@"GRANT\s+[^;]*__EFMigrationsHistory[^;]*\bTO\s+eterna_app\b", RegexOptions.IgnoreCase), sql);

        // Must isolate data_protection from PUBLIC, anon, and authenticated.
        Assert.Contains("REVOKE ALL ON SCHEMA data_protection FROM PUBLIC, eterna_app;", sql, StringComparison.Ordinal);
        Assert.Contains("REVOKE ALL ON SCHEMA data_protection FROM anon", sql, StringComparison.Ordinal);
        Assert.Contains("REVOKE ALL ON SCHEMA data_protection FROM authenticated", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Sql_scripts_have_no_permissive_rls_policies_destructive_ddl_or_supabase_system_schema_grants()
    {
        var sqlFiles = new[]
        {
            "database/production/01-roles-and-schemas.sql",
            "database/production/02-application-permissions.sql",
            "database/production/03-data-protection-permissions.sql"
        };

        foreach (var relativePath in sqlFiles)
        {
            var sql = StripSqlComments(ReadRepoFile(relativePath));

            // No permissive RLS policies.
            Assert.DoesNotMatch(new Regex(@"USING\s*\(\s*true\s*\)", RegexOptions.IgnoreCase), sql);
            Assert.DoesNotMatch(new Regex(@"WITH\s+CHECK\s*\(\s*true\s*\)", RegexOptions.IgnoreCase), sql);

            // No destructive DDL (check SQL statements outside string literals and any dynamic EXECUTE TRUNCATE).
            var sqlWithoutStrings = StripSqlSingleQuotedStrings(sql);
            Assert.DoesNotMatch(new Regex(@"\bDROP\s+(TABLE|SCHEMA|ROLE|DATABASE)\b", RegexOptions.IgnoreCase), sqlWithoutStrings);
            Assert.DoesNotMatch(new Regex(@"\bTRUNCATE\b", RegexOptions.IgnoreCase), sqlWithoutStrings);
            Assert.DoesNotMatch(new Regex(@"\bTRUNCATE\s+(TABLE|ONLY|public\.|data_protection\.)", RegexOptions.IgnoreCase), sql);

            // Never grant access to Supabase system schemas.
            Assert.DoesNotMatch(new Regex(@"GRANT\s+[^;]*\b(auth|storage|realtime|vault|pgbouncer|supabase_migrations)\b", RegexOptions.IgnoreCase), sql);
        }
    }

    private static string ReadRepoFile(string relativePath)
    {
        var fullPath = Path.Combine(RepoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        return File.ReadAllText(fullPath);
    }

    private static string StripSqlComments(string sql)
    {
        var withoutBlockComments = Regex.Replace(sql, @"/\*[\s\S]*?\*/", string.Empty);
        return Regex.Replace(withoutBlockComments, @"--[^\r\n]*", string.Empty);
    }

    private static string StripSqlSingleQuotedStrings(string sql)
    {
        return Regex.Replace(sql, @"'(?:''|[^'])*'", "''");
    }

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "Eterna.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException("Could not locate repository root containing Eterna.slnx.");
    }
}
