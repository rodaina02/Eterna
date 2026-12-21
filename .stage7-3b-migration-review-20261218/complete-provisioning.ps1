# Credential-free, operator-run Phase 7.3B continuation. Run in an interactive
# PowerShell window. Passwords are entered locally and never written to disk.
param([switch]$ValidateOnly, [switch]$ResumeAfterApplication)
$ErrorActionPreference = 'Stop'
$root = 'C:\Projects\Eterna'
$review = Join-Path $root '.stage7-3b-migration-review-20261218'
$psql = 'C:\Program Files\PostgreSQL\18\bin\psql.exe'
$ca = 'D:\Eterna\Eterna Files\prod-ca-2021.crt'
$hostName = 'aws-0-eu-west-1.pooler.supabase.com'
$projectRef = 'jgokcyoeesthmvqvroqr'
$statusFile = Join-Path $review 'operator-status.txt'
$approved = @(
    @('migration-eterna.sql', '333B025AFC2EE98425873C4EA2F7930117D6ADECAA6DCBE76D408FD3C6004E47'),
    @('migration-data-protection.sql', 'CE31DACDC4F20371FC7C5F56E7D7A15F0342A711D3C83E25C788C681769D067C'),
    @('..\database\production\02-application-permissions.sql', '7DF658A47AB4C868338540C7E9EE3D5149237CC1C4160FA59E161826C5BBCA50'),
    @('..\database\production\03-data-protection-permissions.sql', 'D6B4C7F0C6E46330AA2C93584813016FF9631523603EDFD6B6C0A8816DE24438')
)

function Set-Status([string]$value) {
    $script:phase = $value
    Add-Content -LiteralPath $statusFile -Value $value -Encoding ASCII
    Write-Host $value
}
function Set-PasswordEnvironment([Security.SecureString]$secure) {
    $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try {
        $env:PGPASSWORD = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr)
    } finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr)
    }
}
function Invoke-Psql([string]$role, [string[]]$psqlArgs) {
    $login = "$role.$projectRef"
    & $psql -X -w -v ON_ERROR_STOP=1 -h $hostName -p 5432 -d postgres -U $login @psqlArgs
    if ($LASTEXITCODE -ne 0) { throw "psql failed for $role (exit $LASTEXITCODE); stop and inspect committed state." }
}
function Invoke-PsqlReadOnly([string]$role, [string]$sql) {
    $login = "$role.$projectRef"
    $priorPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        # Windows PowerShell 5.1 can remove embedded identifier quotes from
        # native -c arguments. Send the non-secret query on stdin instead.
        $lines = @($sql | & $psql -X -w -A -t -q -v ON_ERROR_STOP=1 -h $hostName -p 5432 -d postgres -U $login -f - 2>&1)
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $priorPreference
    }
    if ($code -ne 0) {
        $diagnostic = ($lines -join ' ')
        $category = if ($diagnostic -match 'password authentication failed') { 'PASSWORD_AUTHENTICATION_FAILED' }
            elseif ($diagnostic -match 'no password supplied') { 'PASSWORD_MISSING' }
            elseif ($diagnostic -match 'Tenant or user not found') { 'POOLER_ROLE_REJECTED' }
            elseif ($diagnostic -match 'certificate|SSL error') { 'TLS_CERTIFICATE_FAILED' }
            elseif ($diagnostic -match 'could not translate host') { 'DNS_FAILED' }
            elseif ($diagnostic -match 'timed out|timeout expired') { 'CONNECT_TIMEOUT' }
            elseif ($diagnostic -match 'permission denied') { 'DATABASE_PERMISSION_DENIED' }
            else { "PSQL_EXIT_$code" }
        throw "Read-only psql check failed for $role, category $category. No SQL write was issued by this check."
    }
    return @($lines | ForEach-Object { $_.ToString() })
}
function Confirm-Identity([string]$role) {
    $sql = "SELECT current_database() || '|' || current_user || '|' || session_user || '|' || current_setting('server_version');"
    $result = @(Invoke-PsqlReadOnly $role $sql)
    $expected = "postgres|$role|$role|17.12"
    if (($result -join '').Trim() -ne $expected) {
        throw "Target identity mismatch for $role; no further operations permitted."
    }
    Write-Host "Verified database, role and PostgreSQL 17.12 for $role; TLS verify-full is required."
}
function Assert-Query([string]$role, [string]$sql, [string]$expected, [string]$label) {
    $result = @(Invoke-PsqlReadOnly $role $sql)
    $observed = ($result -join '').Trim()
    if ($observed -ne $expected) { throw "$label catalog mismatch: observed [$observed], expected [$expected]." }
    Write-Host "Verified: $label"
}

$adminSecret = $null
$migratorSecret = $null
$appSecret = $null
$failed = $false
$phase = 'STARTING'
try {
    Set-Content -LiteralPath $statusFile -Value 'STARTING: no remote changes in this run.' -Encoding ASCII
    Import-Module 'C:\Windows\System32\WindowsPowerShell\v1.0\Modules\Microsoft.PowerShell.Utility\Microsoft.PowerShell.Utility.psd1' -ErrorAction Stop
    if (-not (Test-Path -LiteralPath $psql -PathType Leaf)) { throw 'The approved psql executable is absent.' }
    if (-not (Test-Path -LiteralPath $ca -PathType Leaf)) { throw 'The downloaded Supabase CA certificate is absent.' }
    foreach ($item in $approved) {
        $file = if ($item[0].StartsWith('..\')) { Join-Path $root $item[0].Substring(3) } else { Join-Path $review $item[0] }
        $actual = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
        if ($actual -ne $item[1]) { throw "Approved hash mismatch: $file" }
    }
    Set-Status 'READY: approved SQL hashes and local tools verified; no remote changes yet.'
    if ($ValidateOnly) { return }
    $env:PGSSLMODE = 'verify-full'
    $env:PGSSLROOTCERT = $ca
    $env:PGCONNECT_TIMEOUT = '15'
    if ($ResumeAfterApplication) {
        Set-Status 'RESUME: no credential changes or application migration rerun will occur.'
        $migratorSecret = Read-Host 'Enter the existing eterna_migrator password (local secure prompt)' -AsSecureString
        Set-PasswordEnvironment $migratorSecret
        Set-Status 'RESUME_LOGIN_ATTEMPT: read-only migrator identity check.'
        Confirm-Identity 'eterna_migrator'
        Set-Status 'RESUME_LOGIN_VERIFIED: checking committed migration catalog.'
        Assert-Query 'eterna_migrator' 'SELECT current_setting(''search_path'');' 'public' 'migrator search_path'
        Assert-Query 'eterna_migrator' 'SELECT count(*) FROM public."__EFMigrationsHistory" WHERE "MigrationId" = ''20260913124919_InitialCreate'';' '1' 'committed application migration history'
        Assert-Query 'eterna_migrator' 'SELECT (to_regclass(''public."Clients"'') IS NOT NULL)::int || ''|'' || (to_regclass(''public."ContactSubmissions"'') IS NOT NULL)::int || ''|'' || (to_regclass(''data_protection."__EFMigrationsHistory"'') IS NULL)::int;' '1|1|1' 'application tables present and Data Protection history absent'
        Set-Status 'RESUME_PRECONDITIONS_VERIFIED: Data Protection migration is next.'
        Invoke-Psql 'eterna_migrator' @('-f', (Join-Path $review 'migration-data-protection.sql'))
        Assert-Query 'eterna_migrator' 'SELECT count(*) FROM data_protection."__EFMigrationsHistory" WHERE "MigrationId" = ''20261129222505_InitialDataProtection'';' '1' 'Data Protection migration history'
        Set-Status 'BOTH_MIGRATIONS_COMMITTED: inspect before retrying any later failure.'
        Invoke-Psql 'eterna_migrator' @('-f', (Join-Path $root 'database\production\02-application-permissions.sql'))
        Set-Status 'APPLICATION_PERMISSIONS_COMMITTED: inspect before retrying any later failure.'
        Invoke-Psql 'eterna_migrator' @('-f', (Join-Path $root 'database\production\03-data-protection-permissions.sql'))
        Set-Status 'ALL_APPROVED_SQL_COMMITTED: final read-only catalog verification remains.'
        return
    }
    $adminSecret = Read-Host 'Enter existing Eterna Supabase postgres password (local secure prompt)' -AsSecureString
    Set-PasswordEnvironment $adminSecret
    Confirm-Identity 'postgres'
    Assert-Query 'postgres' 'SELECT (SELECT count(*) FROM pg_roles WHERE rolname IN (''eterna_migrator'',''eterna_app'')) || ''|'' || (to_regclass(''public."Clients"'') IS NULL)::int || ''|'' || (to_regclass(''data_protection."DataProtectionKeys"'') IS NULL)::int;' '2|1|1' 'Step 1 roles exist and migrations are not yet applied'
    Write-Host 'Set a unique password-manager-generated password for eterna_migrator in the two hidden psql prompts.'
    Invoke-Psql 'postgres' @('-c', '\password eterna_migrator')
    Set-Status 'MIGRATOR_CREDENTIAL_SET: role credential changed; app credential pending.'
    Write-Host 'Set a different unique password-manager-generated password for eterna_app in the two hidden psql prompts.'
    Invoke-Psql 'postgres' @('-c', '\password eterna_app')
    Set-Status 'BOTH_CREDENTIALS_SET: role credentials changed; authentication pending.'
    Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
    $migratorSecret = Read-Host 'Enter the new eterna_migrator password (local secure prompt)' -AsSecureString
    Set-PasswordEnvironment $migratorSecret
    Confirm-Identity 'eterna_migrator'
    Assert-Query 'eterna_migrator' "SELECT current_setting('search_path');" 'public' 'migrator search_path'
    Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
    $appSecret = Read-Host 'Enter the new eterna_app password (local secure prompt)' -AsSecureString
    Set-PasswordEnvironment $appSecret
    Confirm-Identity 'eterna_app'
    Assert-Query 'eterna_app' "SELECT current_setting('search_path');" 'public' 'runtime search_path'
    Set-Status 'ROLE_AUTH_VERIFIED: both custom roles authenticated through certificate-validated Session pooler.'
    Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
    Set-PasswordEnvironment $migratorSecret
    Confirm-Identity 'eterna_migrator'
    Assert-Query 'eterna_migrator' 'SELECT (to_regclass(''public."__EFMigrationsHistory"'') IS NULL)::int || ''|'' || (to_regclass(''data_protection."__EFMigrationsHistory"'') IS NULL)::int;' '1|1' 'both migration histories initially absent'
    Invoke-Psql 'eterna_migrator' @('-f', (Join-Path $review 'migration-eterna.sql'))
    Assert-Query 'eterna_migrator' 'SELECT count(*) FROM public."__EFMigrationsHistory" WHERE "MigrationId" = ''20260913124919_InitialCreate'';' '1' 'application migration history'
    Set-Status 'APPLICATION_MIGRATION_COMMITTED: inspect before retrying any later failure.'
    Invoke-Psql 'eterna_migrator' @('-f', (Join-Path $review 'migration-data-protection.sql'))
    Assert-Query 'eterna_migrator' 'SELECT count(*) FROM data_protection."__EFMigrationsHistory" WHERE "MigrationId" = ''20261129222505_InitialDataProtection'';' '1' 'Data Protection migration history'
    Set-Status 'BOTH_MIGRATIONS_COMMITTED: inspect before retrying any later failure.'
    Invoke-Psql 'eterna_migrator' @('-f', (Join-Path $root 'database\production\02-application-permissions.sql'))
    Set-Status 'APPLICATION_PERMISSIONS_COMMITTED: inspect before retrying any later failure.'
    Invoke-Psql 'eterna_migrator' @('-f', (Join-Path $root 'database\production\03-data-protection-permissions.sql'))
    Set-Status 'ALL_APPROVED_SQL_COMMITTED: final read-only catalog verification remains.'
} catch {
    $failed = $true
    $prior = $phase
    $failureType = $_.Exception.GetType().Name
    Set-Status "STOPPED after [$prior], error type [$failureType]. Inspect remote catalog and histories before retry."
    Add-Content -LiteralPath $statusFile -Value ("Sanitized diagnostic at script line {0}: {1}" -f $_.InvocationInfo.ScriptLineNumber, $_.Exception.Message) -Encoding ASCII
    [Console]::Error.WriteLine($_.Exception.Message)
} finally {
    Remove-Item Env:PGPASSWORD,Env:PGSSLMODE,Env:PGSSLROOTCERT,Env:PGCONNECT_TIMEOUT -ErrorAction SilentlyContinue
    if ($adminSecret) { $adminSecret.Dispose() }
    if ($migratorSecret) { $migratorSecret.Dispose() }
    if ($appSecret) { $appSecret.Dispose() }
}
Read-Host 'Press Enter to close this operator window'
if ($failed) { exit 1 }
