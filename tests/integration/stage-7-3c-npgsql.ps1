# Build the credential-free probe first. Enter the runtime password locally only
# after the build succeeds. No secret is passed on the command line or logged.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$project = Join-Path $PSScriptRoot 'stage-7-3c-npgsql\Stage73C.Npgsql.csproj'
Push-Location $root
try {
    & dotnet build $project -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Credential-free Npgsql probe build failed.' }
    $secure = Read-Host 'Enter existing eterna_app password locally' -AsSecureString
    $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { $env:ETERNA_STAGE73C_APP_PASSWORD = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
    $dll = Join-Path $PSScriptRoot 'stage-7-3c-npgsql\bin\Release\net10.0\Stage73C.Npgsql.dll'
    & dotnet $dll
    if ($LASTEXITCODE -ne 0) { throw 'Npgsql probe failed; inspect its sanitized result.' }
} finally {
    Remove-Item Env:ETERNA_STAGE73C_APP_PASSWORD -ErrorAction SilentlyContinue
    if ($secure) { $secure.Dispose() }
    Pop-Location
}
