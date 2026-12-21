param(
    [Parameter(Mandatory = $true)]
    [string]$PfxPath
)

$ErrorActionPreference = 'Stop'

if ($PSVersionTable.PSVersion.Major -lt 7) {
    throw 'Run this check in PowerShell 7 (pwsh) with .NET 10.'
}

if (-not (Test-Path -LiteralPath $PfxPath -PathType Leaf)) {
    throw 'The selected PFX file does not exist.'
}

$securePassword = Read-Host 'Enter the existing PFX password locally' -AsSecureString
$passwordPointer = [IntPtr]::Zero
$password = $null
$rawBytes = $null
$certificate = $null
$phase = 'password_conversion'

try {
    $passwordPointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($securePassword)
    $password = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($passwordPointer)
    $phase = 'file_read'
    $rawBytes = [IO.File]::ReadAllBytes($PfxPath)
    $phase = 'pkcs12_import'
    $certificate = [Security.Cryptography.X509Certificates.X509CertificateLoader]::LoadPkcs12(
        $rawBytes,
        $password,
        [Security.Cryptography.X509Certificates.X509KeyStorageFlags]::EphemeralKeySet)

    $phase = 'private_key_validation'
    if (-not $certificate.HasPrivateKey) { throw [InvalidOperationException]::new('Private key unavailable.') }
    $rsa = [Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($certificate)
    if ($null -eq $rsa) { throw [InvalidOperationException]::new('RSA private key unavailable.') }
    try {
        if ($rsa.KeySize -lt 2048) { throw [InvalidOperationException]::new('RSA key too small.') }
    }
    finally { $rsa.Dispose() }

    Write-Output 'LOCAL_DOTNET_PFX_IMPORT_OK'
}
catch {
    $failure = $_.Exception.GetBaseException()
    Write-Output ('LOCAL_DOTNET_PFX_IMPORT_FAILED phase={0} type={1} hresult=0x{2:X8}' -f
        $phase, $failure.GetType().Name, ($failure.HResult -band 0xffffffff))
    exit 1
}
finally {
    if ($null -ne $certificate) { $certificate.Dispose() }
    if ($rawBytes) { [Array]::Clear($rawBytes, 0, $rawBytes.Length) }
    $password = $null
    if ($passwordPointer -ne [IntPtr]::Zero) {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($passwordPointer)
    }
    $securePassword.Dispose()
}
