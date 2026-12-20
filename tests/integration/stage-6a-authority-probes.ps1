param(
    [string]$PgBin = 'C:\Program Files\PostgreSQL\16\bin',
    [switch]$OwnerMembershipOnly,
    [switch]$CandidateOptionsOnly
)

# Runs only against a new, disposable PostgreSQL 16 cluster. No production SQL
# is edited. Output contains catalog evidence, never the generated password.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$run = Join-Path $root ('.stage6a-' + [guid]::NewGuid().ToString('N'))
$data = Join-Path $run 'data'
$pwfile = Join-Path $run 'password.txt'
$sqlfile = Join-Path $run 'instrumented.sql'
$source = Join-Path $root 'database/production/01-roles-and-schemas.sql'
$psql = Join-Path $PgBin 'psql.exe'
$ctl = Join-Path $PgBin 'pg_ctl.exe'
$started = $false
$results = @()
$oldPassword = $env:PGPASSWORD
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Run-Sql([string]$Sql, [string]$Db = 'postgres', [string]$As = '') {
    $argsList = @('-X','-q','-A','-t','-v','ON_ERROR_STOP=1','-h','127.0.0.1','-p',"$port",'-U','postgres','-d',$Db)
    if ($As) { $argsList += @('-c', "SET SESSION AUTHORIZATION $As") }
    $argsList += @('-c', $Sql)
    $out = & $psql @argsList 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Catalog/fixture SQL failed: $out" }
    return ($out -join "`n").Trim()
}

function Run-Step([string]$Path, [string]$As) {
    $argsList = @('-X','-q','-A','-t','-v','ON_ERROR_STOP=1','-h','127.0.0.1','-p',"$port",'-U','postgres','-d','s6_case',
        '-c', "SET SESSION AUTHORIZATION $As", '-v','VERBOSITY=verbose','-f', $Path)
    $out = & $psql @argsList 2>&1
    return @{ exit = $LASTEXITCODE; output = ($out -join "`n") }
}

function Snapshot {
    $sql = @'
SELECT json_build_object(
 'database_acl', (SELECT datacl::text FROM pg_database WHERE datname=current_database()),
 'admin_set', pg_has_role('s6_admin','eterna_migrator','SET'),
 'owner_set', pg_has_role('s6_owner','eterna_migrator','SET'),
 'app_create', has_database_privilege('eterna_app',current_database(),'CREATE'),
 'migrator_create', has_database_privilege('eterna_migrator',current_database(),'CREATE'),
 'owner_create', has_database_privilege('s6_owner',current_database(),'CREATE'),
 'schema_owner', (SELECT pg_get_userbyid(nspowner) FROM pg_namespace WHERE nspname='data_protection'),
 'memberships', (SELECT coalesce(json_agg(x ORDER BY x.role_name,x.member_name,x.grantor_name),'[]'::json)
   FROM (SELECT roleid, member, grantor, pg_get_userbyid(roleid) AS role_name, pg_get_userbyid(member) AS member_name,
     pg_get_userbyid(grantor) AS grantor_name, admin_option, inherit_option, set_option
     FROM pg_auth_members
     WHERE pg_get_userbyid(roleid) IN ('eterna_app','eterna_migrator','s6_owner','s6_grantor','s6_unrelated')
        OR pg_get_userbyid(member) IN ('eterna_app','eterna_migrator','s6_admin','s6_owner','s6_grantor')) x),
 'roles', (SELECT json_agg(x ORDER BY x.rolname) FROM
   (SELECT rolname,rolsuper,rolcreatedb,rolcreaterole,rolinherit,rolreplication,rolbypassrls,rolcanlogin
    FROM pg_roles WHERE rolname IN ('eterna_app','eterna_migrator','s6_owner','s6_admin')) x),
 'unrelated_create', has_database_privilege('s6_unrelated',current_database(),'CREATE'))
'@
    return (Run-Sql $sql 's6_case' | ConvertFrom-Json)
}

function New-Fixture([bool]$Adopt) {
    Run-Sql 'CREATE ROLE eterna_app LOGIN NOINHERIT; CREATE ROLE eterna_migrator LOGIN NOINHERIT; GRANT eterna_app TO s6_admin WITH ADMIN TRUE, INHERIT FALSE, SET FALSE; GRANT eterna_migrator TO s6_admin WITH ADMIN TRUE, INHERIT FALSE, SET FALSE' | Out-Null
    Run-Sql 'CREATE DATABASE s6_case OWNER s6_admin' | Out-Null
    Run-Sql 'GRANT CREATE ON DATABASE s6_case TO s6_unrelated' 's6_case' | Out-Null
    if ($Adopt) { Run-Sql 'CREATE SCHEMA data_protection AUTHORIZATION s6_owner; GRANT s6_owner TO s6_admin WITH INHERIT FALSE, SET TRUE' 's6_case' | Out-Null }
}

function Remove-Fixture {
    Run-Sql 'DROP DATABASE s6_case' | Out-Null
    Run-Sql 'DROP ROLE eterna_app, eterna_migrator' | Out-Null
    Run-Sql 'REVOKE s6_grantor, s6_owner FROM s6_admin' | Out-Null
}

function Assert-Snapshot($Expected, $Actual, [string]$Case) {
    if (($Expected | ConvertTo-Json -Depth 12 -Compress) -cne ($Actual | ConvertTo-Json -Depth 12 -Compress)) {
        throw "$Case catalog mismatch."
    }
}

function Assert-Provisioned($State, [string]$Case) {
    $dedicated = @($State.roles | Where-Object { $_.rolname -in 'eterna_app','eterna_migrator' })
    if ($dedicated.Count -ne 2 -or $State.schema_owner -ne 'eterna_migrator' -or
        $State.app_create -or $State.migrator_create -or $State.owner_create -or -not $State.unrelated_create) {
        throw "$Case unexpected ownership or database CREATE."
    }
    foreach ($role in $dedicated) {
        if (-not $role.rolcanlogin -or $role.rolsuper -or $role.rolcreatedb -or $role.rolcreaterole -or
            $role.rolinherit -or $role.rolreplication -or $role.rolbypassrls -or $role.rolname -in $State.memberships.member_name) {
            throw "$Case invalid role attributes or outgoing membership."
        }
    }
}

function Assert-Memberships($Before, $After, [string]$Case, [string]$Grantor) {
    # Only the selected incoming administrator row can change permanently.
    if (-not $After.admin_set) { throw "$Case missing effective SET." }
    if ($Before.admin_set) {
        Assert-Snapshot $Before.memberships $After.memberships $Case
        return
    }
    $target = { $_.role_name -eq 'eterna_migrator' -and $_.member_name -eq 's6_admin' -and $_.grantor_name -eq $Grantor }
    $old = @($Before.memberships | Where-Object $target)
    $new = @($After.memberships | Where-Object $target)
    if ($new.Count -ne 1 -or -not $new[0].set_option) { throw "$Case wrong grantor or SET." }
    if ($old.Count) {
        $expected = $old[0].PSObject.Copy()
        $expected.set_option = $true
        Assert-Snapshot $expected $new[0] $Case
    } elseif ($new[0].inherit_option -or $new[0].admin_option) {
        throw "$Case new grant introduced INHERIT or ADMIN."
    }
    $others = { -not (& $target) }
    Assert-Snapshot @($Before.memberships | Where-Object $others) @($After.memberships | Where-Object $others) $Case
}

function Test-ObjectAdoption {
    $fixture = @'
CREATE TABLE public."Clients" ("Id" integer PRIMARY KEY);
CREATE TABLE public."ContactSubmissions" ("Id" integer PRIMARY KEY);
CREATE TABLE public."__EFMigrationsHistory" ("MigrationId" text PRIMARY KEY);
CREATE TABLE data_protection."DataProtectionKeys" ("Id" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, "Xml" text);
CREATE TABLE data_protection."__EFMigrationsHistory" ("MigrationId" text PRIMARY KEY);
ALTER TABLE public."Clients" OWNER TO s6_owner;
ALTER TABLE public."ContactSubmissions" OWNER TO s6_owner;
ALTER TABLE public."__EFMigrationsHistory" OWNER TO s6_owner;
ALTER TABLE data_protection."DataProtectionKeys" OWNER TO s6_owner;
ALTER TABLE data_protection."__EFMigrationsHistory" OWNER TO s6_owner;
'@
    Run-Sql $fixture 's6_case' | Out-Null
    $objects = @'
SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
WHERE n.nspname IN ('public','data_protection') AND c.relkind IN ('r','S')
AND pg_get_userbyid(c.relowner) =
'@
    if ((Run-Sql "$objects 's6_owner'" 's6_case') -ne '6') { throw 'Wrong object fixture owners.' }
    foreach ($role in 'postgres','eterna_migrator') {
        foreach ($file in '02-application-permissions.sql','03-data-protection-permissions.sql') {
            $result = Run-Step (Join-Path $root "database/production/$file") $role
            if ($result.exit -ne 0) { throw "$file as $role failed: $($result.output)" }
        }
        if ((Run-Sql "$objects 'eterna_migrator'" 's6_case') -ne '6') { throw 'Object adoption mismatch.' }
    }
    $runtime = @'
SELECT count(*) FROM public."Clients";
INSERT INTO public."ContactSubmissions" VALUES (1);
UPDATE public."ContactSubmissions" SET "Id"=2 WHERE "Id"=1;
INSERT INTO data_protection."DataProtectionKeys" ("Xml") VALUES ('synthetic');
SELECT count(*) FROM data_protection."DataProtectionKeys";
DO $check$
DECLARE stmt text;
BEGIN
    FOREACH stmt IN ARRAY ARRAY[
        'DELETE FROM public."Clients"', 'DELETE FROM public."ContactSubmissions"',
        'DELETE FROM data_protection."DataProtectionKeys"',
        'SELECT * FROM public."__EFMigrationsHistory"', 'SELECT * FROM data_protection."__EFMigrationsHistory"'
    ] LOOP
        BEGIN
            EXECUTE stmt;
            RAISE EXCEPTION 'Unexpected runtime access';
        EXCEPTION WHEN insufficient_privilege THEN NULL;
        END;
    END LOOP;
END
$check$;
'@
    if ((Run-Sql $runtime 's6_case' 'eterna_app') -notmatch '^0\s+1$') { throw 'Unexpected runtime rows.' }
    Write-Host 'PASS object adoption and rerun, six owners, five runtime operations, five expected 42501 denials'
}

try {
    $expectedVersion = & (Join-Path $PgBin 'postgres.exe') --version
    if ($LASTEXITCODE -ne 0 -or $expectedVersion -notmatch 'PostgreSQL\) 16\.6\b') { throw 'PostgreSQL 16.6 required.' }
    $listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback,0)
    $listener.Start()
    $port = $listener.LocalEndpoint.Port
    $listener.Stop()
    if (Test-Path -LiteralPath $run) { throw 'Run directory already exists.' }
    New-Item -ItemType Directory -Path $run | Out-Null
    $secret = [guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
    [IO.File]::WriteAllText($pwfile,$secret,$utf8)
    $env:PGPASSWORD = $secret
    & (Join-Path $PgBin 'initdb.exe') -D $data -U postgres --auth=scram-sha-256 --pwfile=$pwfile --encoding=UTF8 --no-locale > (Join-Path $run 'init.log') 2>&1
    if ($LASTEXITCODE -ne 0) { throw 'initdb failed.' }
    Remove-Item -LiteralPath $pwfile
    # Avoid piping pg_ctl start: a detached postmaster can inherit the pipe.
    $startArgs = '-D "{0}" -l "{1}" -o "-h 127.0.0.1 -p {2}" -w start' -f $data,(Join-Path $run 'server.log'),$port
    $startProcess = Start-Process -FilePath $ctl -ArgumentList $startArgs -WindowStyle Hidden -PassThru
    $startProcess.WaitForExit()
    if ($startProcess.ExitCode -ne 0) { throw 'pg_ctl start failed.' }
    $started = $true
    $identity = Run-Sql "SELECT json_build_object('dir',current_setting('data_directory'),'port',inet_server_port(),'addr',inet_server_addr()::text,'db',current_database(),'usr',current_user)" | ConvertFrom-Json
    if ([IO.Path]::GetFullPath($identity.dir) -ne [IO.Path]::GetFullPath($data) -or $identity.port -ne $port -or $identity.addr -ne '127.0.0.1/32' -or $identity.db -ne 'postgres' -or $identity.usr -ne 'postgres') {
        throw 'Target identity mismatch; no writes permitted.'
    }
    $results += @{ scenario='identity'; version=$expectedVersion; port=$port; verified=$true }
    Run-Sql 'CREATE ROLE s6_admin LOGIN CREATEROLE CREATEDB; CREATE ROLE s6_owner; CREATE ROLE s6_grantor; CREATE ROLE s6_unrelated; GRANT s6_unrelated TO s6_admin WITH INHERIT TRUE, SET FALSE' | Out-Null
    if ($CandidateOptionsOnly) {
        New-Fixture $true
        Run-Sql 'GRANT eterna_migrator TO s6_owner WITH ADMIN TRUE, INHERIT TRUE, SET FALSE' 's6_case' 's6_admin' | Out-Null
        $before = Snapshot
        Run-Sql 'GRANT eterna_migrator TO s6_owner WITH SET TRUE' 's6_case' 's6_admin' | Out-Null
        $during = Snapshot
        Run-Sql 'GRANT eterna_migrator TO s6_owner WITH SET FALSE' 's6_case' 's6_admin' | Out-Null
        $after = Snapshot
        if (($before.memberships | ConvertTo-Json -Depth 8 -Compress) -ne ($after.memberships | ConvertTo-Json -Depth 8 -Compress)) {
            throw 'Candidate option restoration did not preserve catalog rows.'
        }
        Write-Host ("CANDIDATE " + (@{ before=$before.memberships; during=$during.memberships; after=$after.memberships } | ConvertTo-Json -Depth 8 -Compress))
        Remove-Fixture
        return
    }
    if ($OwnerMembershipOnly) {
        New-Fixture $true
        Run-Sql 'GRANT eterna_migrator TO s6_owner WITH ADMIN TRUE, INHERIT TRUE, SET FALSE' 's6_case' 's6_admin' | Out-Null
        $before = Snapshot
        $ok = Run-Step $source 's6_admin'
        if ($ok.exit -ne 0) { throw "Owner membership scenario failed: $($ok.output)" }
        $after = Snapshot
        Write-Host ("OWNER MEMBERSHIP " + (@{ before=$before.memberships; after=$after.memberships; schema_owner=$after.schema_owner } | ConvertTo-Json -Depth 8 -Compress))
        if (($before.memberships | ConvertTo-Json -Depth 8 -Compress) -ne ($after.memberships | Where-Object { -not ($_.role_name -eq 'eterna_migrator' -and $_.member_name -eq 's6_admin' -and $_.grantor_name -eq 's6_admin') } | ConvertTo-Json -Depth 8 -Compress)) {
            throw 'Existing membership options changed during owner adoption.'
        }
        Remove-Fixture
        return
    }
    $original = [IO.File]::ReadAllText($source)
    $needle = "EXECUTE FORMAT('GRANT CREATE ON DATABASE %I TO eterna_migrator', db_name);"
    if ([regex]::Matches($original,[regex]::Escape($needle)).Count -ne 1) { throw 'Fault insertion point not unique.' }
    $fault = @'
    IF NOT temporary_owner_database_create_added
       OR NOT has_database_privilege('eterna_migrator', db_name, 'CREATE')
       OR NOT has_database_privilege(schema_owner, db_name, 'CREATE')
       OR NOT EXISTS (SELECT FROM pg_auth_members WHERE roleid='eterna_migrator'::regrole
            AND member='s6_admin'::regrole AND grantor='s6_admin'::regrole
            AND NOT admin_option AND inherit_option AND set_option)
       OR NOT EXISTS (SELECT FROM pg_auth_members WHERE roleid='eterna_migrator'::regrole
            AND member='s6_owner'::regrole AND grantor='s6_admin'::regrole
            AND admin_option = @EXISTING@ AND inherit_option = @EXISTING@ AND set_option) THEN
        RAISE EXCEPTION 'S6A_GRANTS_NOT_REACHED';
    END IF;
    RAISE NOTICE 'S6A_GRANT_REACHED admin=011 owner_existing=@EXISTING@ both_create=t';
    RAISE EXCEPTION 'S6A_INJECTED_AFTER_CREATE' USING ERRCODE = 'P6001';
'@

    foreach ($caller in 's6_admin','postgres') {
        Run-Sql 'CREATE DATABASE s6_case OWNER s6_admin' | Out-Null
        Run-Sql 'GRANT CREATE ON DATABASE s6_case TO s6_unrelated' 's6_case' | Out-Null
        $ok = Run-Step $source $caller
        if ($ok.exit -ne 0) { throw "Fresh $caller failed: $($ok.output)" }
        $fresh = Snapshot
        Assert-Provisioned $fresh "fresh-$caller"
        if ($caller -eq 's6_admin' -and -not $fresh.admin_set) { throw 'Fresh admin lacks SET.' }
        Write-Host "PASS fresh-$caller"
        $results += "fresh-$caller"
        Remove-Fixture
    }

    $cases = @(
        'same-grantor-inherit','same-grantor-no-inherit','existing-set','different-grantor-inherit',
        'multiple-grantors','new-incoming','inherited-grantor','inaccessible-grantor',
        'second-existing','second-new','owner-none','owner-existing','owner-minimal','owner-set',
        'owner-other','owner-multiple','owner-denied','outgoing-app','outgoing-migrator'
    )
    foreach ($case in $cases) {
        New-Fixture ($case -like 'owner-*')
        $expectedError = ''
        $path = $source
        $grantor = 's6_admin'
        if ($case -in 'same-grantor-inherit','second-existing','owner-existing','owner-none') {
            Run-Sql 'GRANT eterna_migrator TO s6_admin WITH ADMIN FALSE, INHERIT TRUE, SET FALSE' 's6_case' 's6_admin' | Out-Null
        }
        if ($case -eq 'same-grantor-no-inherit') {
            Run-Sql 'GRANT eterna_migrator TO s6_admin WITH ADMIN FALSE, INHERIT FALSE, SET FALSE' 's6_case' 's6_admin' | Out-Null
        }
        if ($case -eq 'different-grantor-inherit') {
            Run-Sql 'GRANT eterna_migrator TO s6_admin WITH ADMIN TRUE, INHERIT TRUE, SET FALSE' 's6_case' | Out-Null
        }
        if ($case -eq 'existing-set') {
            Run-Sql 'GRANT eterna_migrator TO s6_admin WITH SET TRUE' 's6_case' | Out-Null
        }
        if ($case -eq 'multiple-grantors') {
            Run-Sql 'GRANT eterna_migrator TO s6_grantor WITH ADMIN TRUE, INHERIT FALSE, SET FALSE' 's6_case' | Out-Null
            Run-Sql 'GRANT eterna_migrator TO s6_admin WITH ADMIN FALSE, INHERIT TRUE, SET FALSE' 's6_case' 's6_grantor' | Out-Null
        }
        if ($case -in 'inaccessible-grantor','inherited-grantor','owner-denied') {
            # ADMIN is reachable by membership, but USAGE is required to attribute a grant.
            $inherit = if ($case -eq 'inherited-grantor') { 'TRUE' } else { 'FALSE' }
            $set = if ($case -eq 'inaccessible-grantor') { 'TRUE' } else { 'FALSE' }
            Run-Sql "GRANT eterna_migrator TO s6_grantor WITH ADMIN TRUE, INHERIT FALSE, SET $set;
                REVOKE eterna_migrator FROM s6_admin;
                GRANT s6_grantor TO s6_admin WITH INHERIT $inherit, SET FALSE" 's6_case' | Out-Null
            if ($case -eq 'inaccessible-grantor') { $expectedError = 'No usable ADMIN grantor' }
            if ($case -eq 'inherited-grantor') { $grantor = 's6_grantor' }
            if ($case -eq 'owner-denied') {
                Run-Sql 'GRANT eterna_migrator TO s6_admin WITH ADMIN FALSE, INHERIT FALSE, SET TRUE' 's6_case' | Out-Null
                $expectedError = 'cannot arrange the temporary owner-to-migrator'
            }
        }
        if ($case -like 'second-*') {
            # Normally the earlier SET check makes the defensive second fallback unreachable.
            $reset = if ($case -eq 'second-existing') {
                'GRANT eterna_migrator TO s6_admin WITH SET FALSE GRANTED BY s6_admin;'
            } else {
                'REVOKE eterna_migrator FROM s6_admin GRANTED BY s6_admin;'
            }
            $check = @'
DO $probe$
BEGIN
    IF pg_has_role(current_user,'eterna_migrator','SET') THEN RAISE EXCEPTION 'Unexpected SET'; END IF;
    RAISE NOTICE 'S6A_SECOND_REQUIRED';
END
$probe$;
'@
            $marker = '-- 8. Create or adopt isolated'
            $path = $sqlfile
            [IO.File]::WriteAllText($path,$original.Replace($marker, "$reset`n$check`n$marker"),$utf8)
        }
        if ($case -in 'owner-existing','owner-multiple') {
            Run-Sql 'GRANT eterna_migrator TO s6_owner WITH ADMIN TRUE, INHERIT TRUE, SET FALSE' 's6_case' 's6_admin' | Out-Null
        }
        if ($case -eq 'owner-minimal') {
            Run-Sql 'GRANT eterna_migrator TO s6_owner WITH ADMIN FALSE, INHERIT FALSE, SET FALSE' 's6_case' 's6_admin' | Out-Null
        }
        if ($case -eq 'owner-set') {
            Run-Sql 'GRANT eterna_migrator TO s6_owner WITH ADMIN FALSE, INHERIT FALSE, SET TRUE' 's6_case' 's6_admin' | Out-Null
        }
        if ($case -in 'owner-other','owner-multiple') {
            Run-Sql 'GRANT eterna_migrator TO s6_owner WITH ADMIN FALSE, INHERIT TRUE, SET FALSE' 's6_case' | Out-Null
        }
        if ($case -like 'outgoing-*') {
            $target = 'eterna_' + $case.Split('-')[1]
            Run-Sql "GRANT s6_unrelated TO $target WITH INHERIT FALSE, SET FALSE" 's6_case' | Out-Null
            $expectedError = "$target.*has outgoing membership"
        }

        $before = Snapshot
        if ($case -in 'owner-none','owner-existing') {
            $existing = if ($case -eq 'owner-existing') { 'TRUE' } else { 'FALSE' }
            if ($before.admin_set -or $before.owner_set -or $before.owner_create -or $before.migrator_create) {
                throw "$case rollback fixture already privileged."
            }
            $injection = $fault.Replace('@EXISTING@',$existing)
            [IO.File]::WriteAllText($sqlfile,$original.Replace($needle,($needle + "`n" + $injection)),$utf8)
            $failed = Run-Step $sqlfile 's6_admin'
            if ($failed.exit -ne 3 -or $failed.output -notmatch "S6A_GRANT_REACHED admin=011 owner_existing=$existing both_create=t" -or
                $failed.output -notmatch 'P6001:.*S6A_INJECTED_AFTER_CREATE') {
                throw "Failed to reach expected fault: $($failed.output)"
            }
            Assert-Snapshot $before (Snapshot) $case
            Write-Host "PASS rollback-$case P6001 exit 3 after admin and owner SET and both CREATE, original ACL $($before.database_acl)"
            $results += "rollback-$case"
        }
        $result = Run-Step $path 's6_admin'
        $after = Snapshot
        Write-Host ("CATALOG $case " + ([ordered]@{before=$before.memberships;after=$after.memberships;effective_set=$after.admin_set} | ConvertTo-Json -Depth 8 -Compress))
        if ($expectedError) {
            if ($result.exit -ne 3 -or $result.output -notmatch $expectedError) { throw "$case unexpected rejection result: $($result.output)" }
            Assert-Snapshot $before $after $case
            Write-Host "PASS $case intended rejection exit 3, unchanged snapshot"
        } else {
            if ($result.exit -ne 0) { throw "$case failed: $($result.output)" }
            if ($case -like 'second-*' -and $result.output -notmatch 'S6A_SECOND_REQUIRED') { throw 'Second fallback not reached.' }
            Assert-Provisioned $after $case
            Assert-Memberships $before $after $case $grantor
            if ($case -like 'owner-*') {
                if ($before.owner_set -ne $after.owner_set) { throw "$case effective owner SET changed." }
                $rerun = Run-Step $source 's6_admin'
                if ($rerun.exit -ne 0) { throw "$case rerun failed: $($rerun.output)" }
                Assert-Snapshot $after (Snapshot) $case
            }
            if ($case -eq 'owner-existing') { Test-ObjectAdoption }
            Write-Host "PASS $case exit 0"
        }
        $results += $case
        Remove-Fixture
    }
}
finally {
    if ($started) {
        & $ctl -D $data -m fast -w stop > (Join-Path $run 'stop.log') 2>&1
        if ($LASTEXITCODE -ne 0) { throw "Failed to stop exact cluster at $data; retained for inspection." }
        $check = [System.Net.Sockets.TcpClient]::new()
        try { $check.Connect('127.0.0.1',$port); throw 'Listener still reachable; retained run directory.' }
        catch [System.Net.Sockets.SocketException] { }
        finally { $check.Dispose() }
    }
    $env:PGPASSWORD = $oldPassword
    if (Test-Path -LiteralPath $run) {
        $resolved = (Resolve-Path -LiteralPath $run).Path
        if ((Split-Path -Parent $resolved) -ne $root -or (Split-Path -Leaf $resolved) -notmatch '^\.stage6a-[0-9a-f]{32}$') { throw 'Unsafe cleanup path.' }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
Write-Host ("Completed " + $results.Count + " scenarios.")
