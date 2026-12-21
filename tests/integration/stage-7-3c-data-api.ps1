# Eterna-only, non-mutating Data API isolation check. Enter only a modern
# publishable key at the protected local prompt; never enter a secret/service key.
$ErrorActionPreference = 'Stop'
$secret = $null
$ptr = [IntPtr]::Zero
$client = $null
try {
    $secret = Read-Host 'Enter Eterna sb_publishable_ key locally' -AsSecureString
    $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secret)
    $key = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr)
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr)
    $ptr = [IntPtr]::Zero
    if (-not $key.StartsWith('sb_publishable_', [StringComparison]::Ordinal)) {
        throw 'Only an Eterna modern publishable key is permitted.'
    }
    $client = [System.Net.Http.HttpClient]::new()
    $client.Timeout = [TimeSpan]::FromSeconds(15)
    $client.DefaultRequestHeaders.Add('apikey', $key)
    $key = $null
    $base = 'https://jgokcyoeesthmvqvroqr.supabase.co/rest/v1/'
    foreach ($target in @(@('Clients?select=Id&limit=1','public'), @('DataProtectionKeys?select=Id&limit=1','data_protection'))) {
        $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Get, ($base + $target[0]))
        try {
            $request.Headers.Add('Accept-Profile', $target[1])
            $response = $client.SendAsync($request).GetAwaiter().GetResult()
            try {
                $status = [int]$response.StatusCode
                $category = if ($status -ge 200 -and $status -lt 300) { 'OBJECT_RESPONSE_SECURITY_FAILURE' }
                    elseif ($status -eq 404) { 'NOT_FOUND_OR_API_DISABLED' }
                    elseif ($status -eq 401 -or $status -eq 403) { 'DENIED' }
                    elseif ($status -eq 503) { 'SERVICE_UNAVAILABLE' }
                    else { 'OTHER_NON_SUCCESS' }
                Write-Host "$($target[1]) HTTP=$status category=$category"
                if ($status -ge 200 -and $status -lt 300) { throw 'Eterna object endpoint returned success; stop and inspect provider setting.' }
            } finally { $response.Dispose() }
        } finally { $request.Dispose() }
    }
    Write-Host 'DATA_API_NO_OBJECT_RESPONSE: inspect provider toggle independently; HTTP denial alone does not prove it is disabled.'
} finally {
    if ($ptr -ne [IntPtr]::Zero) { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
    $key = $null
    if ($secret) { $secret.Dispose() }
    if ($client) { $client.Dispose() }
}
