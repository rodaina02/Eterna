-- ============================================================================
-- Eterna Production Provisioning — Step 2: Application Schema Permissions
-- ============================================================================
-- Execution Role:
--   * Fresh database (migrations applied as eterna_migrator):
--       Execute as eterna_migrator (already owns all Eterna tables).
--   * Existing database adoption (tables currently owned by postgres or another role):
--       Execute as the current table owner / Supabase provisioning role (postgres)
--       AFTER 01-roles-and-schemas.sql so ownership can be transferred cleanly
--       to eterna_migrator under PostgreSQL 16 rules.
--
-- Transaction: Atomic (BEGIN / COMMIT).
-- Repeatability: Safely re-runnable after any future EternaDbContext migration.
--
-- Actual Runtime Access Derived from Repository Code:
--   * public."Clients"              -> ClientRepository: SELECT only (read-only at runtime;
--                                      ClientSeed never runs outside Development).
--   * public."ContactSubmissions"   -> ContactSubmissionRepository:
--                                      AddAsync (INSERT) + UpdateEmailDispatchAsync (SELECT + UPDATE).
--                                      Never DELETEs or TRUNCATEs.
--   * public."__EFMigrationsHistory"-> Migration metadata only; ZERO runtime privileges.
--
-- PostgREST & RLS Note:
--   * Eterna accesses PostgreSQL exclusively via ASP.NET Core / Npgsql as eterna_app.
--   * This script revokes ALL table privileges from PUBLIC, anon, and authenticated
--     so PostgREST cannot read or write Eterna tables even if public remains exposed.
--   * Remove "public" from Supabase Dashboard -> Settings -> API -> Exposed Schemas
--     when PostgREST is unused.
--   * Row-Level Security (RLS) is intentionally NOT enabled on public."Clients" or
--     public."ContactSubmissions" at this stage because Eterna has no user/tenant
--     identity context in these tables and permissive USING (true) policies are
--     deliberately prohibited. eterna_app remains NOBYPASSRLS for future RLS adoption.
-- ============================================================================

BEGIN;

-- 1. Precondition checks: fail explicitly if roles or migrated tables are missing.
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'eterna_migrator') THEN
        RAISE EXCEPTION 'Role "eterna_migrator" does not exist. Run 01-roles-and-schemas.sql first.';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'eterna_app') THEN
        RAISE EXCEPTION 'Role "eterna_app" does not exist. Run 01-roles-and-schemas.sql first.';
    END IF;

    IF to_regclass('public."Clients"') IS NULL THEN
        RAISE EXCEPTION 'Table public."Clients" does not exist. Apply EternaDbContext migrations first.';
    END IF;

    IF to_regclass('public."ContactSubmissions"') IS NULL THEN
        RAISE EXCEPTION 'Table public."ContactSubmissions" does not exist. Apply EternaDbContext migrations first.';
    END IF;

    IF to_regclass('public."__EFMigrationsHistory"') IS NULL THEN
        RAISE EXCEPTION 'Table public."__EFMigrationsHistory" does not exist. Apply EternaDbContext migrations first.';
    END IF;
END
$$;

-- 2. Verify or adopt table ownership to eterna_migrator (PostgreSQL 16 safe):
--    * ALTER TABLE ... OWNER TO requires CREATE on the table's schema (public), NOT database CREATE.
--      eterna_migrator holds CREATE on schema public from 01-roles-and-schemas.sql permanently.
--    * Fresh DB: tables are already owned by eterna_migrator (no-op).
--    * Existing DB: caller must be superuser or hold SET membership in both the
--      current table owner and eterna_migrator; otherwise fail with actionable guidance.
--    * No temporary database CREATE is used here (schema ownership rules differ from table ownership).
DO $$
DECLARE
    tbl TEXT;
    current_owner TEXT;
    is_super BOOLEAN;
BEGIN
    SELECT rolsuper INTO is_super FROM pg_roles WHERE rolname = current_user;

    FOREACH tbl IN ARRAY ARRAY['Clients', 'ContactSubmissions', '__EFMigrationsHistory']
    LOOP
        SELECT tableowner
        INTO current_owner
        FROM pg_tables
        WHERE schemaname = 'public' AND tablename = tbl;

        IF current_owner IS DISTINCT FROM 'eterna_migrator' THEN
            IF NOT COALESCE(is_super, FALSE) THEN
                IF current_user <> current_owner AND NOT pg_has_role(current_user, current_owner, 'SET') THEN
                    RAISE EXCEPTION 'Cannot transfer ownership of public."%" from "%" to "eterna_migrator" as "%". On an existing database, run this script as the current owner ("%") or Supabase provisioning role (postgres).',
                        tbl, current_owner, current_user, current_owner;
                END IF;

                IF NOT pg_has_role(current_user, 'eterna_migrator', 'SET') THEN
                    RAISE EXCEPTION 'Current role "%" cannot SET ROLE to "eterna_migrator" to adopt public."%". Run 01-roles-and-schemas.sql as the provisioning role first.',
                        current_user, tbl;
                END IF;
            END IF;

            EXECUTE FORMAT('ALTER TABLE public.%I OWNER TO eterna_migrator', tbl);
        END IF;
    END LOOP;
END
$$;

-- 3. Verify pre-migration default ACL hardening remains in place for
--    objects created by eterna_migrator (global and public schema tables/sequences).
DO $$
BEGIN
    IF EXISTS (
        SELECT 1
        FROM pg_default_acl d
        JOIN pg_roles owner_role ON owner_role.oid = d.defaclrole
        CROSS JOIN LATERAL aclexplode(d.defaclacl) acl
        WHERE owner_role.rolname = 'eterna_migrator'
          AND d.defaclobjtype IN ('r', 'S')
          AND (d.defaclnamespace = 0 OR d.defaclnamespace = 'public'::regnamespace)
          AND (
              acl.grantee = 0
              OR acl.grantee = (SELECT oid FROM pg_roles WHERE rolname = 'eterna_app')
              OR EXISTS (
                  SELECT 1 FROM pg_roles r
                  WHERE r.rolname IN ('anon', 'authenticated') AND r.oid = acl.grantee
              )
          )
    ) THEN
        RAISE EXCEPTION 'Unsafe default table/sequence privileges remain for eterna_migrator in public or globally (PUBLIC, eterna_app, anon, or authenticated). Re-run 01-roles-and-schemas.sql and inspect pg_default_acl.';
    END IF;
END
$$;

-- 4. Revoke all privileges on Eterna application tables from PUBLIC, eterna_app,
--    and Supabase PostgREST roles (anon, authenticated) if present.
REVOKE ALL ON TABLE public."Clients" FROM PUBLIC, eterna_app;
REVOKE ALL ON TABLE public."ContactSubmissions" FROM PUBLIC, eterna_app;
REVOKE ALL ON TABLE public."__EFMigrationsHistory" FROM PUBLIC, eterna_app;

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') THEN
        EXECUTE 'REVOKE ALL ON TABLE public."Clients" FROM anon';
        EXECUTE 'REVOKE ALL ON TABLE public."ContactSubmissions" FROM anon';
        EXECUTE 'REVOKE ALL ON TABLE public."__EFMigrationsHistory" FROM anon';
    END IF;

    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') THEN
        EXECUTE 'REVOKE ALL ON TABLE public."Clients" FROM authenticated';
        EXECUTE 'REVOKE ALL ON TABLE public."ContactSubmissions" FROM authenticated';
        EXECUTE 'REVOKE ALL ON TABLE public."__EFMigrationsHistory" FROM authenticated';
    END IF;
END
$$;

-- 5. Ensure runtime role has USAGE (and strictly no CREATE) on public.
REVOKE CREATE ON SCHEMA public FROM eterna_app;
GRANT USAGE ON SCHEMA public TO eterna_app;

-- 6. Grant exact least-privilege runtime DML to eterna_app:
--    * Clients: read-only (SELECT).
--    * ContactSubmissions: SELECT, INSERT, UPDATE (no DELETE, no TRUNCATE).
--    * __EFMigrationsHistory: no runtime grants.
GRANT SELECT ON TABLE public."Clients" TO eterna_app;
GRANT SELECT, INSERT, UPDATE ON TABLE public."ContactSubmissions" TO eterna_app;

-- 7. Effective-privilege post-condition assertions (catches inherited, PUBLIC, or ownership leaks).
DO $$
BEGIN
    IF has_schema_privilege('eterna_app', 'public', 'CREATE') THEN
        RAISE EXCEPTION 'Post-check failed: eterna_app holds effective CREATE privilege on schema public.';
    END IF;

    IF has_table_privilege('eterna_app', 'public."Clients"', 'INSERT')
       OR has_table_privilege('eterna_app', 'public."Clients"', 'UPDATE')
       OR has_table_privilege('eterna_app', 'public."Clients"', 'DELETE')
       OR has_table_privilege('eterna_app', 'public."Clients"', 'TRUNCATE') THEN
        RAISE EXCEPTION 'Post-check failed: eterna_app holds write privilege beyond SELECT on public."Clients".';
    END IF;

    IF has_table_privilege('eterna_app', 'public."ContactSubmissions"', 'DELETE')
       OR has_table_privilege('eterna_app', 'public."ContactSubmissions"', 'TRUNCATE') THEN
        RAISE EXCEPTION 'Post-check failed: eterna_app holds DELETE or TRUNCATE privilege on public."ContactSubmissions".';
    END IF;

    IF has_table_privilege('eterna_app', 'public."__EFMigrationsHistory"', 'SELECT')
       OR has_table_privilege('eterna_app', 'public."__EFMigrationsHistory"', 'INSERT')
       OR has_table_privilege('eterna_app', 'public."__EFMigrationsHistory"', 'UPDATE')
       OR has_table_privilege('eterna_app', 'public."__EFMigrationsHistory"', 'DELETE') THEN
        RAISE EXCEPTION 'Post-check failed: eterna_app holds unexpected privilege on public."__EFMigrationsHistory".';
    END IF;
END
$$;

COMMIT;
