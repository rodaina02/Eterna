# Eterna-only, operator-run managed PostgreSQL permission probes.
# No password, connection string, or SQL result rows are written to disk.
$ErrorActionPreference = 'Stop'
$psql = 'C:\Program Files\PostgreSQL\18\bin\psql.exe'
$ca = 'D:\Eterna\Eterna Files\prod-ca-2021.crt'
$hostName = 'aws-0-eu-west-1.pooler.supabase.com'
$ref = 'jgokcyoeesthmvqvroqr'
$userName = "eterna_app.$ref"
$secure = $null
$ptr = [IntPtr]::Zero

function Invoke-Read([string]$sql) {
    $lines = @($sql | & $psql -X -w -A -t -q -v ON_ERROR_STOP=1 -h $hostName -p 5432 -d postgres -U $userName -f - 2>&1)
    if ($LASTEXITCODE -ne 0) { throw 'Read-only identity/catalog check failed; no probe writes issued.' }
    return ($lines -join "`n").Trim()
}

function Invoke-Probe([string]$name, [string]$sql, [string]$expected) {
    # One psql session and one explicit outer transaction per probe. A savepoint
    # contains each attempted operation; the outer transaction always rolls back.
    $inputSql = @"
\set ON_ERROR_STOP off
\set VERBOSITY sqlstate
BEGIN;
SAVEPOINT probe;
$sql
\echo PROBE_STATE $name :SQLSTATE
ROLLBACK TO SAVEPOINT probe;
ROLLBACK;
"@
    $lines = @($inputSql | & $psql -X -w -A -t -q -h $hostName -p 5432 -d postgres -U $userName -f - 2>&1)
    $code = $LASTEXITCODE
    $joined = ($lines | ForEach-Object { $_.ToString() }) -join "`n"
    $match = [regex]::Match($joined, "(?m)^PROBE_STATE $([regex]::Escape($name)) ([0-9A-Z]{5})\s*$")
    if ($code -ne 0 -or -not $match.Success) { throw "Probe $name did not return a complete SQLSTATE; stop and inspect remotely before retry." }
    $actual = $match.Groups[1].Value
    Write-Host "$name SQLSTATE=$actual expected=$expected"
    if ($actual -ne $expected) { throw "Probe $name failed its permission assertion; stop the batch." }
}

try {
    if (-not (Test-Path -LiteralPath $psql -PathType Leaf)) { throw 'Approved psql client missing.' }
    if (-not (Test-Path -LiteralPath $ca -PathType Leaf)) { throw 'Supabase CA certificate missing.' }
    $env:PGSSLMODE = 'verify-full'
    $env:PGSSLROOTCERT = $ca
    $env:PGCONNECT_TIMEOUT = '15'
    $secure = Read-Host 'Enter existing eterna_app password locally' -AsSecureString
    $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    $env:PGPASSWORD = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr)
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr)
    $ptr = [IntPtr]::Zero

    $identity = Invoke-Read "SELECT current_database() || '|' || current_user || '|' || session_user || '|' || current_setting('server_version') || '|' || current_setting('search_path');"
    if ($identity -ne 'postgres|eterna_app|eterna_app|17.12|public') { throw 'Database, role, version or search_path mismatch; no probe writes issued.' }
    $baseline = Invoke-Read 'SELECT (SELECT count(*) FROM public."Clients") || ''|'' || (SELECT count(*) FROM public."ContactSubmissions") || ''|'' || (SELECT count(*) FROM data_protection."DataProtectionKeys") || ''|'' || (SELECT count(*) FROM public."__EFMigrationsHistory") || ''|'' || (SELECT count(*) FROM data_protection."__EFMigrationsHistory");'
    if ($baseline -ne '0|0|0|1|1') { throw 'Unexpected application rows or migration history; no probe writes issued.' }
    $tls = Invoke-Read 'SELECT ssl::int || ''|'' || version || ''|'' || cipher FROM pg_stat_ssl WHERE pid = pg_backend_pid();'
    if ($tls -notmatch '^1\|TLSv1\.[23]\|[A-Z0-9_]+$') { throw 'Session TLS was not verified; no probe writes issued.' }
    Write-Host "TARGET_VERIFIED project=$ref database=postgres role=eterna_app TLS=$tls rows=$baseline"

    $id = [guid]::NewGuid().ToString()
    $client = "INSERT INTO public.`"Clients`" (`"Id`",`"Name`",`"Slug`",`"Industry`",`"Services`",`"Technologies`",`"Featured`",`"DisplayOrder`",`"IsActive`",`"CreatedAt`",`"UpdatedAt`") VALUES ('$id','Synthetic','stage73c-$id','Test',ARRAY[]::text[],ARRAY[]::text[],false,0,true,now(),now());"
    $contact = "INSERT INTO public.`"ContactSubmissions`" (`"Id`",`"Name`",`"Email`",`"Service`",`"Message`",`"SubmittedAt`",`"EmailSent`",`"Status`",`"HoneypotHit`") VALUES ('$id','Synthetic','synthetic@example.invalid','Test','Synthetic authorization probe',now(),false,'New',false);"

    Invoke-Probe 'clients_select' 'SELECT count(*) FROM public."Clients";' '00000'
    Invoke-Probe 'contacts_select' 'SELECT count(*) FROM public."ContactSubmissions";' '00000'
    Invoke-Probe 'keys_select' 'SELECT count(*) FROM data_protection."DataProtectionKeys";' '00000'
    Invoke-Probe 'clients_insert_denied' $client '42501'
    Invoke-Probe 'clients_update_denied' 'UPDATE public."Clients" SET "Name"=''Synthetic'' WHERE false;' '42501'
    Invoke-Probe 'clients_delete_denied' 'DELETE FROM public."Clients" WHERE false;' '42501'
    Invoke-Probe 'clients_truncate_denied' 'TRUNCATE public."Clients";' '42501'
    $contactWrite = $contact + "`nUPDATE public.`"ContactSubmissions`" SET `"Status`"='Updated' WHERE `"Id`"='$id';`nDO `$check`$ BEGIN IF NOT EXISTS (SELECT 1 FROM public.`"ContactSubmissions`" WHERE `"Id`"='$id' AND `"Status`"='Updated') THEN RAISE EXCEPTION 'Synthetic insert/update not observed'; END IF; END `$check`$;"
    Invoke-Probe 'contacts_insert_update_allowed' $contactWrite '00000'
    Invoke-Probe 'contacts_delete_denied' 'DELETE FROM public."ContactSubmissions" WHERE false;' '42501'
    Invoke-Probe 'contacts_truncate_denied' 'TRUNCATE public."ContactSubmissions";' '42501'
    Invoke-Probe 'keys_update_denied' 'UPDATE data_protection."DataProtectionKeys" SET "FriendlyName"=''Synthetic'' WHERE false;' '42501'
    Invoke-Probe 'keys_delete_denied' 'DELETE FROM data_protection."DataProtectionKeys" WHERE false;' '42501'
    Invoke-Probe 'keys_truncate_denied' 'TRUNCATE data_protection."DataProtectionKeys";' '42501'
    Invoke-Probe 'app_history_select_denied' 'SELECT count(*) FROM public."__EFMigrationsHistory";' '42501'
    Invoke-Probe 'app_history_insert_denied' 'INSERT INTO public."__EFMigrationsHistory" ("MigrationId","ProductVersion") VALUES (''synthetic'',''0'');' '42501'
    Invoke-Probe 'dp_history_select_denied' 'SELECT count(*) FROM data_protection."__EFMigrationsHistory";' '42501'
    Invoke-Probe 'dp_history_insert_denied' 'INSERT INTO data_protection."__EFMigrationsHistory" ("MigrationId","ProductVersion") VALUES (''synthetic'',''0'');' '42501'
    Invoke-Probe 'sequence_select' 'SELECT last_value FROM data_protection."DataProtectionKeys_Id_seq";' '00000'
    $sequencePrivileges = Invoke-Read 'SELECT has_sequence_privilege(current_user,''data_protection."DataProtectionKeys_Id_seq"'',''USAGE'')::int || ''|'' || has_sequence_privilege(current_user,''data_protection."DataProtectionKeys_Id_seq"'',''SELECT'')::int || ''|'' || has_sequence_privilege(current_user,''data_protection."DataProtectionKeys_Id_seq"'',''UPDATE'')::int;'
    if ($sequencePrivileges -ne '1|1|0') { throw 'Identity sequence privilege mismatch; no nextval or setval was executed.' }
    Write-Host "sequence_privileges USAGE|SELECT|UPDATE=$sequencePrivileges (catalog check; no sequence mutation)"
    Invoke-Probe 'schema_create_denied' 'CREATE TABLE data_protection.stage73c_forbidden (id integer);' '42501'
    Invoke-Probe 'public_create_denied' 'CREATE TABLE public.stage73c_forbidden (id integer);' '42501'
    Invoke-Probe 'role_set_denied' 'SET ROLE eterna_migrator;' '42501'

    $final = Invoke-Read 'SELECT (SELECT count(*) FROM public."Clients") || ''|'' || (SELECT count(*) FROM public."ContactSubmissions") || ''|'' || (SELECT count(*) FROM data_protection."DataProtectionKeys") || ''|'' || (SELECT count(*) FROM public."__EFMigrationsHistory") || ''|'' || (SELECT count(*) FROM data_protection."__EFMigrationsHistory");'
    if ($final -ne $baseline) { throw 'Post-probe row counts changed; stop.' }
    Write-Host "PROBES_COMPLETE counts=$final"
} finally {
    if ($ptr -ne [IntPtr]::Zero) { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
    Remove-Item Env:PGPASSWORD,Env:PGSSLMODE,Env:PGSSLROOTCERT,Env:PGCONNECT_TIMEOUT -ErrorAction SilentlyContinue
    if ($secure) { $secure.Dispose() }
}
