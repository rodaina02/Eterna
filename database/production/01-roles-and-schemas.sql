-- ============================================================================
-- Eterna Production Provisioning — Step 1: Roles and Schemas
-- ============================================================================
-- Execute as: Supabase provisioning/admin role (postgres) BEFORE EF migrations
--             (or before adopting an existing database).
-- Transaction: Atomic (BEGIN / COMMIT).
-- Repeatability: Safe to re-run; preserves existing passwords if already set.
--
-- Role Membership Policy:
--   * PostgreSQL 16 NOINHERIT does NOT prevent SET ROLE when a membership path
--     permits it. eterna_app and eterna_migrator are dedicated identities and
--     may not be members of ANY other roles, regardless of INHERIT/SET/ADMIN.
--     Unexpected outgoing memberships fail closed and must be reviewed/revoked
--     manually; this script never alters unrelated role memberships.
--   * Authorized administrators may be members OF eterna_migrator (incoming
--     membership) when they need SET ROLE authority for ownership operations.
--
-- Database-Level Privilege Policy:
--   * Direct database CREATE and TEMPORARY privileges are revoked from
--     eterna_app and eterna_migrator; CONNECT is granted directly.
--   * Effective database CREATE privilege for both Eterna roles is asserted FALSE.
--   * TEMPORARY inherited through PUBLIC is permitted and is not asserted FALSE.
--   * PUBLIC database privileges are intentionally NOT revoked here to avoid
--     breaking Supabase-managed services/roles. If PUBLIC retains database TEMP
--     on Supabase, inspect pg_database.datacl and document accordingly.
--
-- Security Notes:
--   * No passwords are set in this file. After running this script, set strong
--     random passwords out-of-band in a secure operator session:
--       ALTER ROLE eterna_migrator WITH PASSWORD '<from-secret-manager>';
--       ALTER ROLE eterna_app      WITH PASSWORD '<from-secret-manager>';
--   * Supabase system schemas (auth, storage, realtime, vault, etc.) are untouched.
--
-- PUBLIC Schema Policy (global hardening on schema "public" only):
--   * REVOKE CREATE ON SCHEMA public FROM PUBLIC is intentional database-wide hardening.
--     It removes the default ability for every role to create objects in "public" unless
--     explicitly granted CREATE on schema public. This affects Supabase PostgREST roles
--     (anon, authenticated) and other non-system roles that previously relied on PUBLIC.
--   * eterna_migrator receives explicit USAGE, CREATE on schema public; eterna_app receives
--     USAGE only. Supabase system schemas are not modified.
--
-- PostgreSQL 16 Schema vs. Table Ownership (not interchangeable):
--   * ALTER SCHEMA ... OWNER TO requires the new owner to hold CREATE on the database.
--   * ALTER TABLE ... OWNER TO requires the new owner to hold CREATE on the table's schema.
--   * Permanent database CREATE is revoked from eterna_migrator after Step 6. Existing-schema
--     adoption therefore uses a temporary database CREATE grant (Step 8) granted only by an
--     authorized provisioning administrator, revoked in the same transaction immediately after
--     ALTER SCHEMA succeeds. Neither Eterna role receives database CREATE or a
--     direct TEMPORARY grant. Existing PUBLIC database privileges remain intact.
-- ============================================================================

BEGIN;

-- 1. Precondition checks: refuse template databases and require CREATEROLE/superuser.
DO $$
DECLARE
    current_db TEXT := current_database();
    can_create_role BOOLEAN;
BEGIN
    IF current_db IN ('template0', 'template1') THEN
        RAISE EXCEPTION 'Refusing to provision Eterna roles in template database: %', current_db;
    END IF;

    SELECT (rolsuper OR rolcreaterole)
    INTO can_create_role
    FROM pg_roles
    WHERE rolname = current_user;

    IF NOT COALESCE(can_create_role, FALSE) THEN
        RAISE EXCEPTION 'Current role "%" lacks CREATEROLE privilege required for Step 1 provisioning.', current_user;
    END IF;
END
$$;

-- 2. Create or authority-aware harden both dedicated roles.
--    CREATE ROLE defaults are deliberately relied on for the security-sensitive
--    false attributes that a restricted CREATEROLE caller cannot explicitly set.
--    For existing roles, alter only attributes that differ. A non-superuser must
--    have ADMIN OPTION on each target role; unsafe SUPERUSER or REPLICATION targets
--    cannot be corrected by that caller. CREATEDB/BYPASSRLS can be removed only
--    when the caller itself has the corresponding authority. The postcondition
--    verifies every required attribute regardless of which authority path ran.
DO $$
DECLARE
    target_name TEXT;
    target_role pg_roles%ROWTYPE;
    caller_role pg_roles%ROWTYPE;
    alter_options TEXT[];
    alter_sql TEXT;
BEGIN
    SELECT * INTO caller_role FROM pg_roles WHERE rolname = current_user;

    FOREACH target_name IN ARRAY ARRAY['eterna_migrator', 'eterna_app'] LOOP
        SELECT * INTO target_role FROM pg_roles WHERE rolname = target_name;

        IF NOT FOUND THEN
            -- PostgreSQL 16 defaults SUPERUSER, CREATEDB, CREATEROLE,
            -- REPLICATION, and BYPASSRLS to false. Do not spell those options
            -- here: ALTER/CREATE attribute checks differ for restricted callers.
            EXECUTE FORMAT('CREATE ROLE %I WITH LOGIN NOINHERIT', target_name);
        ELSE
            IF NOT caller_role.rolsuper THEN
                IF target_role.rolsuper THEN
                    RAISE EXCEPTION 'Cannot harden existing role "%" as non-superuser "%": the role has SUPERUSER. Run Step 1 as a PostgreSQL superuser or remove SUPERUSER through an authorized operator.', target_name, current_user;
                END IF;

                IF target_role.rolreplication THEN
                    RAISE EXCEPTION 'Cannot harden existing role "%" as non-superuser "%": PostgreSQL does not permit CREATEROLE administrators to alter a replication role. Run Step 1 as a PostgreSQL superuser.', target_name, current_user;
                END IF;

                IF NOT pg_has_role(current_user, target_name, 'MEMBER WITH ADMIN OPTION') THEN
                    RAISE EXCEPTION 'Current role "%" lacks ADMIN OPTION on existing role "%" required to harden its attributes. Grant authorized incoming ADMIN OPTION membership, then rerun Step 1.', current_user, target_name;
                END IF;

                IF target_role.rolcreatedb AND NOT caller_role.rolcreatedb THEN
                    RAISE EXCEPTION 'Cannot remove CREATEDB from existing role "%" as "%": the provisioning caller must itself have CREATEDB authority. Run Step 1 as a suitably authorized administrator.', target_name, current_user;
                END IF;

                IF target_role.rolbypassrls AND NOT caller_role.rolbypassrls THEN
                    RAISE EXCEPTION 'Cannot remove BYPASSRLS from existing role "%" as "%": the provisioning caller must itself have BYPASSRLS authority. Run Step 1 as a suitably authorized administrator.', target_name, current_user;
                END IF;
            END IF;

            alter_options := ARRAY[]::TEXT[];

            IF NOT target_role.rolcanlogin THEN
                alter_options := array_append(alter_options, 'LOGIN');
            END IF;
            IF target_role.rolsuper THEN
                alter_options := array_append(alter_options, 'NOSUPERUSER');
            END IF;
            IF target_role.rolcreatedb THEN
                alter_options := array_append(alter_options, 'NOCREATEDB');
            END IF;
            IF target_role.rolcreaterole THEN
                alter_options := array_append(alter_options, 'NOCREATEROLE');
            END IF;
            IF target_role.rolinherit THEN
                alter_options := array_append(alter_options, 'NOINHERIT');
            END IF;
            IF target_role.rolreplication THEN
                alter_options := array_append(alter_options, 'NOREPLICATION');
            END IF;
            IF target_role.rolbypassrls THEN
                alter_options := array_append(alter_options, 'NOBYPASSRLS');
            END IF;

            IF cardinality(alter_options) > 0 THEN
                alter_sql := FORMAT('ALTER ROLE %I WITH %s', target_name, array_to_string(alter_options, ' '));
                EXECUTE alter_sql;
            END IF;
        END IF;
    END LOOP;

    IF EXISTS (
        SELECT 1
        FROM pg_roles
        WHERE rolname IN ('eterna_app', 'eterna_migrator')
          AND (NOT rolcanlogin OR rolsuper OR rolcreatedb OR rolcreaterole
               OR rolinherit OR rolreplication OR rolbypassrls)
    ) THEN
        RAISE EXCEPTION 'Post-hardening verification failed: eterna_app and eterna_migrator must be LOGIN, NOSUPERUSER, NOCREATEDB, NOCREATEROLE, NOINHERIT, NOREPLICATION, and NOBYPASSRLS.';
    END IF;
END
$$;

-- 4. Reject every outgoing role membership from either dedicated Eterna role.
DO $$
DECLARE
    unexpected_app_roles TEXT;
    unexpected_migrator_roles TEXT;
BEGIN
    -- A membership row with member = eterna_app means eterna_app is a member
    -- of the granted role. Reject all edges, not only privileged parents or
    -- edges with particular INHERIT/SET/ADMIN options.
    SELECT string_agg(parent_r.rolname, ', ' ORDER BY parent_r.rolname)
    INTO unexpected_app_roles
    FROM pg_auth_members am
    JOIN pg_roles parent_r ON parent_r.oid = am.roleid
    JOIN pg_roles member_r ON member_r.oid = am.member
    WHERE member_r.rolname = 'eterna_app';

    IF unexpected_app_roles IS NOT NULL THEN
        RAISE EXCEPTION 'Role "eterna_app" has outgoing membership(s) in [%]. Review and revoke these memberships manually as an authorized role before provisioning.', unexpected_app_roles;
    END IF;

    -- Incoming administrator memberships (member = administrator, roleid =
    -- eterna_migrator) are intentionally not selected or rejected here.
    SELECT string_agg(parent_r.rolname, ', ' ORDER BY parent_r.rolname)
    INTO unexpected_migrator_roles
    FROM pg_auth_members am
    JOIN pg_roles parent_r ON parent_r.oid = am.roleid
    JOIN pg_roles member_r ON member_r.oid = am.member
    WHERE member_r.rolname = 'eterna_migrator';

    IF unexpected_migrator_roles IS NOT NULL THEN
        RAISE EXCEPTION 'Role "eterna_migrator" has outgoing membership(s) in [%]. Review and revoke these memberships manually as an authorized role before provisioning.', unexpected_migrator_roles;
    END IF;
END
$$;

-- The provisioning caller may be a superuser or an authorized incoming member
-- of eterna_migrator. Ensure SET authority before the later SET LOCAL ROLE.
DO $$
DECLARE
    grantor_oid OID;
BEGIN
    -- Pin an authorized direct ADMIN holder. Prefer the caller, otherwise
    -- require privileges usable now (USAGE), not merely a membership path.
    SELECT am.member INTO grantor_oid
    FROM pg_auth_members am
    WHERE am.roleid = 'eterna_migrator'::regrole AND am.admin_option
      AND pg_has_role(am.member, 'USAGE')
    ORDER BY (pg_get_userbyid(am.member) = current_user) DESC, am.member
    LIMIT 1;

    IF NOT pg_has_role(current_user, 'eterna_migrator', 'SET') THEN
        IF pg_has_role(current_user, 'eterna_migrator', 'MEMBER WITH ADMIN OPTION') THEN
            IF grantor_oid IS NULL THEN
                RAISE EXCEPTION 'No usable ADMIN grantor for eterna_migrator. Use a provisioning role with direct or inherited grant authority.';
            END IF;

            IF EXISTS (
                SELECT 1 FROM pg_auth_members am
                WHERE am.roleid = 'eterna_migrator'::regrole
                  AND am.member = (SELECT oid FROM pg_roles WHERE rolname = current_user)
                  AND am.grantor = grantor_oid
            ) THEN
                EXECUTE FORMAT('GRANT eterna_migrator TO %I WITH SET TRUE GRANTED BY %I', current_user, pg_get_userbyid(grantor_oid));
            ELSE
                EXECUTE FORMAT('GRANT eterna_migrator TO %I WITH INHERIT FALSE, SET TRUE GRANTED BY %I', current_user, pg_get_userbyid(grantor_oid));
            END IF;
        ELSE
            RAISE EXCEPTION 'Current role "%" lacks SET/ADMIN authority for "eterna_migrator" required to harden its default privileges. Run Step 1 as the authorized provisioning role.', current_user;
        END IF;
    END IF;

    IF NOT pg_has_role(current_user, 'eterna_migrator', 'SET') THEN
        RAISE EXCEPTION 'Current role "%" still lacks SET authority for "eterna_migrator" after membership setup.', current_user;
    END IF;
END
$$;

-- 5. Pin deterministic search_path for both Eterna roles.
ALTER ROLE eterna_migrator SET search_path = public;
ALTER ROLE eterna_app SET search_path = public;

-- 6. Establish explicit database-level privileges for Eterna roles without modifying PUBLIC or
--    unrelated Supabase-managed roles:
--    * Revoke all direct database privileges (including CREATE and TEMPORARY) from eterna_app.
--    * Grant CONNECT only on the current database to eterna_app and eterna_migrator.
--    * Verify neither role has effective database CREATE (including via PUBLIC).
--    * PUBLIC TEMPORARY is permitted; the direct revocations above do not alter PUBLIC.
DO $$
DECLARE
    db_name TEXT := current_database();
BEGIN
    EXECUTE FORMAT('REVOKE ALL ON DATABASE %I FROM eterna_app', db_name);
    EXECUTE FORMAT('REVOKE CREATE, TEMPORARY ON DATABASE %I FROM eterna_migrator', db_name);

    EXECUTE FORMAT('GRANT CONNECT ON DATABASE %I TO eterna_migrator', db_name);
    EXECUTE FORMAT('GRANT CONNECT ON DATABASE %I TO eterna_app', db_name);

    IF has_database_privilege('eterna_app', db_name, 'CREATE') THEN
        RAISE EXCEPTION 'Role "eterna_app" still holds effective CREATE privilege on database "%" (likely via PUBLIC). Revoke database CREATE from PUBLIC or inspect pg_database.datacl.', db_name;
    END IF;
END
$$;

-- 7. Configure public schema permissions (intentional global hardening on schema "public"):
--    * Revoke CREATE on public from PUBLIC (affects all roles without an explicit CREATE grant).
--    * Revoke CREATE on public from eterna_app.
--    * Grant USAGE, CREATE on public to eterna_migrator for EternaDbContext migrations.
--    * Grant USAGE only on public to eterna_app.
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
REVOKE CREATE ON SCHEMA public FROM eterna_app;
GRANT USAGE, CREATE ON SCHEMA public TO eterna_migrator;
GRANT USAGE ON SCHEMA public TO eterna_app;

-- 8. Create or adopt isolated data_protection schema owned by eterna_migrator.
--    Fresh DB: CREATE SCHEMA AUTHORIZATION (caller holds database CREATE; new owner need not).
--    Existing DB adoption: ALTER SCHEMA ... OWNER TO requires eterna_migrator to hold temporary
--    database CREATE (see PostgreSQL 16). Grant → transfer → revoke in this transaction only.
DO $$
DECLARE
    db_name TEXT := current_database();
    is_super BOOLEAN;
    can_grant_db_create BOOLEAN;
    schema_owner TEXT;
    grantor_oid OID;
    owner_oid OID;
    original_grant pg_auth_members%ROWTYPE;
    restored_grant pg_auth_members%ROWTYPE;
    owner_set_changed BOOLEAN := FALSE;
    temporary_owner_database_create_added BOOLEAN := FALSE;
BEGIN
    SELECT rolsuper INTO is_super FROM pg_roles WHERE rolname = current_user;

    -- Use the same grantor selection for both SET checks and owner cleanup.
    SELECT am.member INTO grantor_oid
    FROM pg_auth_members am
    WHERE am.roleid = 'eterna_migrator'::regrole AND am.admin_option
      AND pg_has_role(am.member, 'USAGE')
    ORDER BY (pg_get_userbyid(am.member) = current_user) DESC, am.member
    LIMIT 1;

    IF NOT COALESCE(is_super, FALSE)
       AND NOT pg_has_role(current_user, 'eterna_migrator', 'SET') THEN
        IF pg_has_role(current_user, 'eterna_migrator', 'MEMBER WITH ADMIN OPTION') THEN
            IF grantor_oid IS NULL THEN
                RAISE EXCEPTION 'No usable ADMIN grantor for eterna_migrator. Use a provisioning role with direct or inherited grant authority.';
            END IF;

            IF EXISTS (
                SELECT 1 FROM pg_auth_members am
                WHERE am.roleid = 'eterna_migrator'::regrole
                  AND am.member = (SELECT oid FROM pg_roles WHERE rolname = current_user)
                  AND am.grantor = grantor_oid
            ) THEN
                EXECUTE FORMAT('GRANT eterna_migrator TO %I WITH SET TRUE GRANTED BY %I', current_user, pg_get_userbyid(grantor_oid));
            ELSE
                EXECUTE FORMAT('GRANT eterna_migrator TO %I WITH INHERIT FALSE, SET TRUE GRANTED BY %I', current_user, pg_get_userbyid(grantor_oid));
            END IF;
        ELSE
            RAISE EXCEPTION 'Current role "%" lacks ADMIN/SET membership in "eterna_migrator" needed to create or adopt schema "data_protection".', current_user;
        END IF;
    END IF;

    IF NOT COALESCE(is_super, FALSE)
       AND NOT pg_has_role(current_user, 'eterna_migrator', 'SET') THEN
        RAISE EXCEPTION 'Current role "%" still lacks SET authority for "eterna_migrator" needed to create or adopt schema "data_protection".', current_user;
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'data_protection') THEN
        CREATE SCHEMA data_protection AUTHORIZATION eterna_migrator;
    ELSE
        SELECT pg_get_userbyid(nspowner), nspowner
        INTO schema_owner, owner_oid
        FROM pg_namespace
        WHERE nspname = 'data_protection';

        IF schema_owner IS DISTINCT FROM 'eterna_migrator' THEN
            IF NOT COALESCE(is_super, FALSE) THEN
                IF current_user <> schema_owner AND NOT pg_has_role(current_user, schema_owner, 'SET') THEN
                    RAISE EXCEPTION 'Cannot transfer ownership of schema "data_protection" from "%" to "eterna_migrator" as "%". Run Step 1 as the current schema owner ("%") or Supabase provisioning role (postgres).',
                        schema_owner, current_user, schema_owner;
                END IF;

                IF NOT pg_has_role(current_user, 'eterna_migrator', 'SET') THEN
                    RAISE EXCEPTION 'Current role "%" cannot SET ROLE to "eterna_migrator" to adopt schema "data_protection". Ensure Step 1 is run as the provisioning role.', current_user;
                END IF;

                -- ALTER SCHEMA must execute as its current owner. If this
                -- restricted caller is only a SET-capable member of that owner,
                -- temporarily let the owner SET ROLE to the new owner as well.
                -- Snapshot only the row this grantor can change.
                IF NOT pg_has_role(schema_owner, 'eterna_migrator', 'SET') THEN
                    IF grantor_oid IS NULL OR NOT pg_has_role(current_user, 'eterna_migrator', 'MEMBER WITH ADMIN OPTION') THEN
                        RAISE EXCEPTION 'Current role "%" cannot arrange the temporary owner-to-migrator SET membership needed to adopt schema "data_protection" from "%". Run Step 1 as the schema owner or an authorized provisioning administrator.', current_user, schema_owner;
                    END IF;

                    SELECT am.* INTO original_grant FROM pg_auth_members am
                    WHERE am.roleid = 'eterna_migrator'::regrole
                      AND am.member = owner_oid AND am.grantor = grantor_oid;
                    IF FOUND THEN
                        EXECUTE FORMAT('GRANT eterna_migrator TO %I WITH SET TRUE GRANTED BY %I', schema_owner, pg_get_userbyid(grantor_oid));
                    ELSE
                        EXECUTE FORMAT('GRANT eterna_migrator TO %I WITH INHERIT FALSE, SET TRUE GRANTED BY %I', schema_owner, pg_get_userbyid(grantor_oid));
                    END IF;
                    owner_set_changed := TRUE;

                    IF NOT pg_has_role(schema_owner, 'eterna_migrator', 'SET') THEN
                        RAISE EXCEPTION 'Temporary SET authority from schema owner "%" to "eterna_migrator" was not established.', schema_owner;
                    END IF;
                END IF;
            END IF;

            can_grant_db_create := COALESCE(is_super, FALSE)
                OR has_database_privilege(current_user, db_name, 'CREATE');

            IF NOT can_grant_db_create THEN
                RAISE EXCEPTION 'Current role "%" cannot GRANT temporary database CREATE to "eterna_migrator" on "%" for schema adoption. Run Step 1 as Supabase provisioning role (postgres).', current_user, db_name;
            END IF;

            -- PostgreSQL 16 requires the executing old owner and the new owner
            -- to have database CREATE for ALTER SCHEMA ... OWNER TO. Grant only
            -- missing privileges and revoke only grants added by this block.
            IF NOT COALESCE(is_super, FALSE)
               AND NOT has_database_privilege(schema_owner, db_name, 'CREATE') THEN
                EXECUTE FORMAT('GRANT CREATE ON DATABASE %I TO %I', db_name, schema_owner);
                temporary_owner_database_create_added := TRUE;
            END IF;
            EXECUTE FORMAT('GRANT CREATE ON DATABASE %I TO eterna_migrator', db_name);
            IF NOT COALESCE(is_super, FALSE) THEN
                EXECUTE FORMAT('SET LOCAL ROLE %I', schema_owner);
            END IF;
            ALTER SCHEMA data_protection OWNER TO eterna_migrator;
            IF NOT COALESCE(is_super, FALSE) THEN
                RESET ROLE;
            END IF;
            EXECUTE FORMAT('REVOKE CREATE ON DATABASE %I FROM eterna_migrator', db_name);
            IF temporary_owner_database_create_added THEN
                EXECUTE FORMAT('REVOKE CREATE ON DATABASE %I FROM %I', db_name, schema_owner);
            END IF;

            IF has_database_privilege('eterna_migrator', db_name, 'CREATE') THEN
                RAISE EXCEPTION 'Post-adoption check failed: "eterna_migrator" must not retain effective database CREATE on "%".', db_name;
            END IF;

            IF owner_set_changed THEN
                IF original_grant.roleid IS NULL THEN
                    EXECUTE FORMAT('REVOKE eterna_migrator FROM %I GRANTED BY %I', schema_owner, pg_get_userbyid(grantor_oid));
                ELSE
                    -- Effective SET was false, so this row originally had SET FALSE.
                    EXECUTE FORMAT('GRANT eterna_migrator TO %I WITH SET FALSE GRANTED BY %I', schema_owner, pg_get_userbyid(grantor_oid));
                END IF;

                SELECT am.* INTO restored_grant FROM pg_auth_members am
                WHERE am.roleid = 'eterna_migrator'::regrole
                  AND am.member = owner_oid AND am.grantor = grantor_oid;
                IF restored_grant IS DISTINCT FROM original_grant
                   OR pg_has_role(schema_owner, 'eterna_migrator', 'SET') THEN
                    RAISE EXCEPTION 'Temporary owner-to-migrator SET membership for "%" was not restored after schema adoption.', schema_owner;
                END IF;
            END IF;
        END IF;
    END IF;
END
$$;

-- 9. Lock down data_protection schema: revoke from PUBLIC and Supabase PostgREST roles if present.
-- The schema is owned by eterna_migrator. Restricted provisioning callers use the
-- already-verified SET authority so these ownership-sensitive ACL changes succeed.
SET LOCAL ROLE eterna_migrator;
REVOKE ALL ON SCHEMA data_protection FROM PUBLIC;
REVOKE ALL ON SCHEMA data_protection FROM eterna_app;

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') THEN
        EXECUTE 'REVOKE ALL ON SCHEMA data_protection FROM anon';
    END IF;

    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') THEN
        EXECUTE 'REVOKE ALL ON SCHEMA data_protection FROM authenticated';
    END IF;
END
$$;

-- Runtime role receives USAGE only on data_protection (no CREATE / DDL).
GRANT USAGE ON SCHEMA data_protection TO eterna_app;
RESET ROLE;

-- 10. Establish restrictive defaults before any Eterna migrations run. Default ACLs
--     are additive: schema-specific REVOKE cannot cancel a global grant, so revoke
--     unsafe grantees both globally and in each managed schema. This changes only
--     defaults owned by eterna_migrator for tables/sequences; global changes apply
--     to tables/sequences it creates in any schema. Run as eterna_migrator so the
--     target role has authority over its own defaults. SET LOCAL is transaction-scoped.
SET LOCAL ROLE eterna_migrator;

ALTER DEFAULT PRIVILEGES FOR ROLE eterna_migrator REVOKE ALL ON TABLES FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE eterna_migrator REVOKE ALL ON SEQUENCES FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE eterna_migrator REVOKE ALL ON TABLES FROM eterna_app;
ALTER DEFAULT PRIVILEGES FOR ROLE eterna_migrator REVOKE ALL ON SEQUENCES FROM eterna_app;

DO $$
DECLARE
    principal TEXT;
    managed_schema TEXT;
BEGIN
    FOREACH managed_schema IN ARRAY ARRAY['public', 'data_protection'] LOOP
        EXECUTE FORMAT('ALTER DEFAULT PRIVILEGES FOR ROLE eterna_migrator IN SCHEMA %I REVOKE ALL ON TABLES FROM PUBLIC', managed_schema);
        EXECUTE FORMAT('ALTER DEFAULT PRIVILEGES FOR ROLE eterna_migrator IN SCHEMA %I REVOKE ALL ON SEQUENCES FROM PUBLIC', managed_schema);
        EXECUTE FORMAT('ALTER DEFAULT PRIVILEGES FOR ROLE eterna_migrator IN SCHEMA %I REVOKE ALL ON TABLES FROM eterna_app', managed_schema);
        EXECUTE FORMAT('ALTER DEFAULT PRIVILEGES FOR ROLE eterna_migrator IN SCHEMA %I REVOKE ALL ON SEQUENCES FROM eterna_app', managed_schema);
    END LOOP;

    -- Supabase roles are optional on vanilla PostgreSQL and in some installations.
    FOREACH principal IN ARRAY ARRAY['anon', 'authenticated'] LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = principal) THEN
            EXECUTE FORMAT('ALTER DEFAULT PRIVILEGES FOR ROLE eterna_migrator REVOKE ALL ON TABLES FROM %I', principal);
            EXECUTE FORMAT('ALTER DEFAULT PRIVILEGES FOR ROLE eterna_migrator REVOKE ALL ON SEQUENCES FROM %I', principal);
            FOREACH managed_schema IN ARRAY ARRAY['public', 'data_protection'] LOOP
                EXECUTE FORMAT('ALTER DEFAULT PRIVILEGES FOR ROLE eterna_migrator IN SCHEMA %I REVOKE ALL ON TABLES FROM %I', managed_schema, principal);
                EXECUTE FORMAT('ALTER DEFAULT PRIVILEGES FOR ROLE eterna_migrator IN SCHEMA %I REVOKE ALL ON SEQUENCES FROM %I', managed_schema, principal);
            END LOOP;
        END IF;
    END LOOP;

    -- Structured verification covers both global and managed-schema ACL rows,
    -- every table/sequence privilege type, and PUBLIC (grantee OID 0).
    IF EXISTS (
        SELECT 1
        FROM pg_default_acl d
        JOIN pg_roles owner_role ON owner_role.oid = d.defaclrole
        CROSS JOIN LATERAL aclexplode(d.defaclacl) acl
        WHERE owner_role.rolname = 'eterna_migrator'
          AND d.defaclobjtype IN ('r', 'S')
          AND (d.defaclnamespace = 0 OR d.defaclnamespace IN (
              SELECT oid FROM pg_namespace WHERE nspname IN ('public', 'data_protection')
          ))
          AND (
              acl.grantee = 0
              OR acl.grantee = (SELECT oid FROM pg_roles WHERE rolname = 'eterna_app')
              OR EXISTS (
                  SELECT 1 FROM pg_roles r
                  WHERE r.rolname IN ('anon', 'authenticated') AND r.oid = acl.grantee
              )
          )
    ) THEN
        RAISE EXCEPTION 'Unsafe default table/sequence privileges remain for eterna_migrator (PUBLIC, eterna_app, anon, or authenticated). Inspect pg_default_acl before running migrations.';
    END IF;
END
$$;

RESET ROLE;

-- 11. Effective-privilege post-condition assertions (permanent posture after Step 6/8).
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

    IF has_schema_privilege('eterna_app', 'public', 'CREATE') THEN
        RAISE EXCEPTION 'Post-check failed: eterna_app must not hold effective CREATE privilege on schema public.';
    END IF;

    IF has_schema_privilege('eterna_app', 'data_protection', 'CREATE') THEN
        RAISE EXCEPTION 'Post-check failed: eterna_app must not hold effective CREATE privilege on schema data_protection.';
    END IF;
END
$$;

COMMIT;
