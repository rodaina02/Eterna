-- ============================================================================
-- Eterna Production Provisioning — Step 3: Data Protection Key-Store Permissions
-- ============================================================================
-- Execution Role:
--   * Fresh database (migrations applied as eterna_migrator):
--       Execute as eterna_migrator (already owns data_protection schema and tables).
--   * Existing database adoption (schema/tables currently owned by postgres or another role):
--       Execute as the current owner / Supabase provisioning role (postgres)
--       AFTER 01-roles-and-schemas.sql so ownership can be transferred cleanly
--       to eterna_migrator under PostgreSQL 16 rules.
--
-- Transaction: Atomic (BEGIN / COMMIT).
-- Repeatability: Safely re-runnable after any future DataProtectionKeyContext migration.
--
-- Actual Runtime Access Derived from EntityFrameworkCoreXmlRepository & Warmup:
--   * data_protection schema                  -> USAGE only (NO CREATE / DDL).
--   * data_protection."DataProtectionKeys"    -> SELECT (GetAllElements) + INSERT (StoreElement).
--                                                Append-only: NO UPDATE, NO DELETE, NO TRUNCATE.
--   * data_protection."DataProtectionKeys" Id -> USAGE, SELECT on identity sequence for INSERT.
--   * data_protection."__EFMigrationsHistory" -> ZERO runtime privileges.
--
-- PostgREST Isolation:
--   * data_protection must NEVER be added to Supabase PostgREST Exposed Schemas.
--   * ALL privileges on schema, tables, and sequence are revoked from PUBLIC,
--     anon, and authenticated.
-- ============================================================================

BEGIN;

-- 1. Precondition checks: fail explicitly if roles, schema, tables, or identity sequence are missing.
DO $$
DECLARE
    seq_name TEXT;
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'eterna_migrator') THEN
        RAISE EXCEPTION 'Role "eterna_migrator" does not exist. Run 01-roles-and-schemas.sql first.';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'eterna_app') THEN
        RAISE EXCEPTION 'Role "eterna_app" does not exist. Run 01-roles-and-schemas.sql first.';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'data_protection') THEN
        RAISE EXCEPTION 'Schema "data_protection" does not exist. Run 01-roles-and-schemas.sql first.';
    END IF;

    IF to_regclass('data_protection."DataProtectionKeys"') IS NULL THEN
        RAISE EXCEPTION 'Table data_protection."DataProtectionKeys" does not exist. Apply DataProtectionKeyContext migrations first.';
    END IF;

    IF to_regclass('data_protection."__EFMigrationsHistory"') IS NULL THEN
        RAISE EXCEPTION 'Table data_protection."__EFMigrationsHistory" does not exist. Apply DataProtectionKeyContext migrations first.';
    END IF;

    seq_name := pg_get_serial_sequence('data_protection."DataProtectionKeys"', 'Id');
    IF seq_name IS NULL THEN
        RAISE EXCEPTION 'Identity sequence for data_protection."DataProtectionKeys"("Id") was not found.';
    END IF;
END
$$;

-- 2. Verify or adopt ownership of data_protection schema and tables to eterna_migrator.
--    PostgreSQL 16 (not interchangeable):
--      * ALTER SCHEMA ... OWNER TO requires the new owner to hold CREATE on the database
--        → temporary GRANT CREATE ON DATABASE to eterna_migrator, then REVOKE in this transaction.
--      * ALTER TABLE ... OWNER TO requires CREATE on schema data_protection (satisfied once
--        eterna_migrator owns the schema; no temporary database CREATE for tables).
DO $$
DECLARE
    db_name TEXT := current_database();
    schema_owner TEXT;
    tbl TEXT;
    current_owner TEXT;
    is_super BOOLEAN;
    can_grant_db_create BOOLEAN;
BEGIN
    SELECT rolsuper INTO is_super FROM pg_roles WHERE rolname = current_user;

    SELECT pg_get_userbyid(nspowner)
    INTO schema_owner
    FROM pg_namespace
    WHERE nspname = 'data_protection';

    IF schema_owner IS DISTINCT FROM 'eterna_migrator' THEN
        IF NOT COALESCE(is_super, FALSE) THEN
            IF current_user <> schema_owner AND NOT pg_has_role(current_user, schema_owner, 'SET') THEN
                RAISE EXCEPTION 'Cannot transfer ownership of schema "data_protection" from "%" to "eterna_migrator" as "%". On an existing database, run this script as the current owner ("%") or Supabase provisioning role (postgres).',
                    schema_owner, current_user, schema_owner;
            END IF;

            IF NOT pg_has_role(current_user, 'eterna_migrator', 'SET') THEN
                RAISE EXCEPTION 'Current role "%" cannot SET ROLE to "eterna_migrator" to adopt schema "data_protection". Run 01-roles-and-schemas.sql as the provisioning role first.',
                    current_user;
            END IF;
        END IF;

        can_grant_db_create := COALESCE(is_super, FALSE)
            OR has_database_privilege(current_user, db_name, 'CREATE');

        IF NOT can_grant_db_create THEN
            RAISE EXCEPTION 'Current role "%" cannot GRANT temporary database CREATE to "eterna_migrator" on "%" for schema adoption. Run this script as Supabase provisioning role (postgres).', current_user, db_name;
        END IF;

        EXECUTE FORMAT('GRANT CREATE ON DATABASE %I TO eterna_migrator', db_name);
        ALTER SCHEMA data_protection OWNER TO eterna_migrator;
        EXECUTE FORMAT('REVOKE CREATE ON DATABASE %I FROM eterna_migrator', db_name);

        IF has_database_privilege('eterna_migrator', db_name, 'CREATE') THEN
            RAISE EXCEPTION 'Post-adoption check failed: "eterna_migrator" must not retain effective database CREATE on "%".', db_name;
        END IF;
    END IF;

    FOREACH tbl IN ARRAY ARRAY['DataProtectionKeys', '__EFMigrationsHistory']
    LOOP
        SELECT tableowner
        INTO current_owner
        FROM pg_tables
        WHERE schemaname = 'data_protection' AND tablename = tbl;

        IF current_owner IS DISTINCT FROM 'eterna_migrator' THEN
            IF NOT COALESCE(is_super, FALSE) THEN
                IF current_user <> current_owner AND NOT pg_has_role(current_user, current_owner, 'SET') THEN
                    RAISE EXCEPTION 'Cannot transfer ownership of data_protection."%" from "%" to "eterna_migrator" as "%". On an existing database, run this script as the current owner ("%") or Supabase provisioning role (postgres).',
                        tbl, current_owner, current_user, current_owner;
                END IF;

                IF NOT pg_has_role(current_user, 'eterna_migrator', 'SET') THEN
                    RAISE EXCEPTION 'Current role "%" cannot SET ROLE to "eterna_migrator" to adopt data_protection."%". Run 01-roles-and-schemas.sql as the provisioning role first.',
                        current_user, tbl;
                END IF;
            END IF;

            EXECUTE FORMAT('ALTER TABLE data_protection.%I OWNER TO eterna_migrator', tbl);
        END IF;
    END LOOP;
END
$$;

-- 3. Verify pre-migration default ACL hardening remains in place for
--    objects created by eterna_migrator (global and data_protection tables/sequences).
DO $$
BEGIN
    IF EXISTS (
        SELECT 1
        FROM pg_default_acl d
        JOIN pg_roles owner_role ON owner_role.oid = d.defaclrole
        CROSS JOIN LATERAL aclexplode(d.defaclacl) acl
        WHERE owner_role.rolname = 'eterna_migrator'
          AND d.defaclobjtype IN ('r', 'S')
          AND (d.defaclnamespace = 0 OR d.defaclnamespace = 'data_protection'::regnamespace)
          AND (
              acl.grantee = 0
              OR acl.grantee = (SELECT oid FROM pg_roles WHERE rolname = 'eterna_app')
              OR EXISTS (
                  SELECT 1 FROM pg_roles r
                  WHERE r.rolname IN ('anon', 'authenticated') AND r.oid = acl.grantee
              )
          )
    ) THEN
        RAISE EXCEPTION 'Unsafe default table/sequence privileges remain for eterna_migrator in data_protection or globally (PUBLIC, eterna_app, anon, or authenticated). Re-run 01-roles-and-schemas.sql and inspect pg_default_acl.';
    END IF;
END
$$;

-- 4. Revoke all privileges on schema, tables, and identity sequence from PUBLIC,
--    eterna_app, and Supabase PostgREST roles (anon, authenticated) if present.
REVOKE ALL ON SCHEMA data_protection FROM PUBLIC, eterna_app;
REVOKE ALL ON TABLE data_protection."DataProtectionKeys" FROM PUBLIC, eterna_app;
REVOKE ALL ON TABLE data_protection."__EFMigrationsHistory" FROM PUBLIC, eterna_app;

DO $$
DECLARE
    seq_name TEXT := pg_get_serial_sequence('data_protection."DataProtectionKeys"', 'Id');
BEGIN
    EXECUTE FORMAT('REVOKE ALL ON SEQUENCE %s FROM PUBLIC, eterna_app', seq_name);

    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') THEN
        EXECUTE 'REVOKE ALL ON SCHEMA data_protection FROM anon';
        EXECUTE 'REVOKE ALL ON TABLE data_protection."DataProtectionKeys" FROM anon';
        EXECUTE 'REVOKE ALL ON TABLE data_protection."__EFMigrationsHistory" FROM anon';
        EXECUTE FORMAT('REVOKE ALL ON SEQUENCE %s FROM anon', seq_name);
    END IF;

    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') THEN
        EXECUTE 'REVOKE ALL ON SCHEMA data_protection FROM authenticated';
        EXECUTE 'REVOKE ALL ON TABLE data_protection."DataProtectionKeys" FROM authenticated';
        EXECUTE 'REVOKE ALL ON TABLE data_protection."__EFMigrationsHistory" FROM authenticated';
        EXECUTE FORMAT('REVOKE ALL ON SEQUENCE %s FROM authenticated', seq_name);
    END IF;
END
$$;

-- 5. Grant exact least-privilege append-only runtime access to eterna_app:
--    * USAGE only on data_protection schema (no CREATE).
--    * SELECT and INSERT only on DataProtectionKeys (no UPDATE, DELETE, TRUNCATE).
--    * USAGE and SELECT on the Id identity sequence (required for INSERT ... RETURNING "Id").
--    * Zero privileges on data_protection."__EFMigrationsHistory".
GRANT USAGE ON SCHEMA data_protection TO eterna_app;
GRANT SELECT, INSERT ON TABLE data_protection."DataProtectionKeys" TO eterna_app;

DO $$
DECLARE
    seq_name TEXT := pg_get_serial_sequence('data_protection."DataProtectionKeys"', 'Id');
BEGIN
    EXECUTE FORMAT('GRANT USAGE, SELECT ON SEQUENCE %s TO eterna_app', seq_name);
END
$$;

-- 6. Effective-privilege post-condition assertions (catches inherited, PUBLIC, or ownership leaks).
DO $$
DECLARE
    db_name TEXT := current_database();
BEGIN
    IF has_database_privilege('eterna_app', db_name, 'CREATE') THEN
        RAISE EXCEPTION 'Post-check failed: eterna_app must not hold effective database CREATE on "%".', db_name;
    END IF;

    IF has_database_privilege('eterna_migrator', db_name, 'CREATE') THEN
        RAISE EXCEPTION 'Post-check failed: eterna_migrator must not hold permanent database CREATE on "%".', db_name;
    END IF;

    IF has_schema_privilege('eterna_app', 'data_protection', 'CREATE') THEN
        RAISE EXCEPTION 'Post-check failed: eterna_app holds effective CREATE privilege on schema data_protection.';
    END IF;

    IF has_table_privilege('eterna_app', 'data_protection."DataProtectionKeys"', 'UPDATE')
       OR has_table_privilege('eterna_app', 'data_protection."DataProtectionKeys"', 'DELETE')
       OR has_table_privilege('eterna_app', 'data_protection."DataProtectionKeys"', 'TRUNCATE') THEN
        RAISE EXCEPTION 'Post-check failed: eterna_app holds UPDATE, DELETE, or TRUNCATE privilege on data_protection."DataProtectionKeys".';
    END IF;

    IF has_table_privilege('eterna_app', 'data_protection."__EFMigrationsHistory"', 'SELECT')
       OR has_table_privilege('eterna_app', 'data_protection."__EFMigrationsHistory"', 'INSERT')
       OR has_table_privilege('eterna_app', 'data_protection."__EFMigrationsHistory"', 'UPDATE')
       OR has_table_privilege('eterna_app', 'data_protection."__EFMigrationsHistory"', 'DELETE') THEN
        RAISE EXCEPTION 'Post-check failed: eterna_app holds unexpected privilege on data_protection."__EFMigrationsHistory".';
    END IF;
END
$$;

COMMIT;
