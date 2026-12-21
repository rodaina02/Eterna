param(
    [Parameter(Mandatory = $true)]
    [string]$Site,
    [switch]$SelfTest
)

$ErrorActionPreference = 'Stop'

function Assert-IisHost([xml]$Config, [string]$PublishDirectory) {
    # The SDK places system.webServer inside location in generated web.config.
    $hosts = @($Config.SelectNodes('/configuration/location/system.webServer/aspNetCore | /configuration/system.webServer/aspNetCore'))
    $handlers = @($Config.SelectNodes('/configuration/location/system.webServer/handlers/add[@name="aspNetCore"] | /configuration/system.webServer/handlers/add[@name="aspNetCore"]'))
    if ($hosts.Count -ne 1 -or $handlers.Count -ne 1 -or $handlers[0].GetAttribute('modules') -cne 'AspNetCoreModuleV2') {
        throw 'Generated IIS web.config does not have one ASP.NET Core Module V2 host and handler.'
    }

    $hostNode = $hosts[0]
    if ($hostNode.GetAttribute('hostingModel') -ine 'inprocess') {
        throw 'Generated IIS web.config must use in-process hosting.'
    }

    $processPath = $hostNode.GetAttribute('processPath')
    $arguments = $hostNode.GetAttribute('arguments')
    $dllLaunch = $processPath -ceq 'dotnet' -and $arguments -ceq '.\Eterna.Web.dll'
    $apphostLaunch = $processPath -ceq '.\Eterna.Web.exe' -and [string]::IsNullOrWhiteSpace($arguments) -and
        (Test-Path -LiteralPath (Join-Path $PublishDirectory 'Eterna.Web.exe') -PathType Leaf)
    if (-not ($dllLaunch -or $apphostLaunch)) {
        throw 'Generated IIS web.config does not launch the expected Eterna framework-dependent host.'
    }
}

$sitePath = (Resolve-Path -LiteralPath $Site -ErrorAction Stop).Path
foreach ($relative in @('Eterna.Web.dll', 'Eterna.Web.deps.json', 'Eterna.Web.runtimeconfig.json', 'web.config', 'wwwroot/css/tokens.css', 'wwwroot/js/eterna.core.js')) {
    if (-not (Test-Path -LiteralPath (Join-Path $sitePath $relative) -PathType Leaf)) {
        throw "Publish artifact is missing $relative"
    }
}

$webConfigText = Get-Content -LiteralPath (Join-Path $sitePath 'web.config') -Raw
Assert-IisHost ([xml]$webConfigText) $sitePath

$runtime = Get-Content -LiteralPath (Join-Path $sitePath 'Eterna.Web.runtimeconfig.json') -Raw | ConvertFrom-Json
if ($runtime.runtimeOptions.tfm -cne 'net10.0' -or
    -not @($runtime.runtimeOptions.frameworks | Where-Object { $_.name -ceq 'Microsoft.AspNetCore.App' }).Count) {
    throw 'Publish artifact does not target net10.0 with the ASP.NET Core shared framework.'
}

foreach ($relative in @('appsettings.Development.json', 'secrets.json', '.env', '.git', 'database', 'tests', 'integration')) {
    if (Test-Path -LiteralPath (Join-Path $sitePath $relative)) {
        throw "Publish artifact contains forbidden path $relative"
    }
}
if (Get-ChildItem -LiteralPath $sitePath -Recurse -File -Include '*.pfx', '*.key', '*.pem', '*.crt' | Select-Object -First 1) {
    throw 'Publish artifact contains certificate or key material.'
}

if ($SelfTest) {
    $dllLaunch = 'processPath="dotnet" arguments=".\Eterna.Web.dll"'
    if (-not $webConfigText.Contains($dllLaunch)) { throw 'Self-test requires the observed DLL-launch publish form.' }
    $apphostConfig = $webConfigText.Replace($dllLaunch, 'processPath=".\Eterna.Web.exe" arguments=""')
    Assert-IisHost ([xml]$apphostConfig) $sitePath

    $invalid = @(
        @{ Name = 'out-of-process'; Xml = $webConfigText.Replace('hostingModel="inprocess"', 'hostingModel="outofprocess"') },
        @{ Name = 'wrong assembly'; Xml = $webConfigText.Replace('.\Eterna.Web.dll', '.\Other.Web.dll') },
        @{ Name = 'wrong executable'; Xml = $apphostConfig.Replace('.\Eterna.Web.exe', '.\Other.Web.exe') },
        @{ Name = 'missing ANCM V2'; Xml = $webConfigText.Replace('AspNetCoreModuleV2', 'OtherModule') },
        @{ Name = 'missing host'; Xml = $webConfigText.Replace('<aspNetCore ', '<otherHost ') }
    )
    foreach ($case in $invalid) {
        if ($case.Xml -ceq $webConfigText -and $case.Name -ne 'wrong executable') {
            throw "Self-test did not alter the $($case.Name) configuration."
        }
        $rejected = $false
        try { Assert-IisHost ([xml]$case.Xml) $sitePath } catch { $rejected = $true }
        if (-not $rejected) { throw "Validator accepted the $($case.Name) configuration." }
    }
    Write-Host 'VALIDATOR_SELF_TEST_PASSED: DLL and apphost accepted; five invalid hosts rejected.'
}

Write-Host 'PUBLISH_ARTIFACT_VALIDATED'
