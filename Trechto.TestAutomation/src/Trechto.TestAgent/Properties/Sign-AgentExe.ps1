param(
    [Parameter(Mandatory = $true)]
    [string]$ExePath,
    [switch]$TrustForCurrentUser
)

$ErrorActionPreference = "Stop"
$certificateScript = Join-Path $PSScriptRoot "New-DevCertificate.ps1"
& $certificateScript -TrustForCurrentUser:$TrustForCurrentUser | Write-Output
$subject = "CN=Trechto Test Agent Development"
$certificate = Get-ChildItem Cert:\CurrentUser\My |
    Where-Object { $_.Subject -eq $subject -and $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date) } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1
if (-not $certificate) { throw "No usable development signing certificate was found in the current user's certificate store." }

$resolvedExe = (Resolve-Path -LiteralPath $ExePath).Path
$signature = Set-AuthenticodeSignature -FilePath $resolvedExe -Certificate $certificate -HashAlgorithm SHA256
if ($signature.Status -ne [System.Management.Automation.SignatureStatus]::Valid) {
    throw "Authenticode signing failed: $($signature.StatusMessage)"
}
Write-Output "Signed: $resolvedExe"
Write-Output "Certificate: $($certificate.Subject) [$($certificate.Thumbprint)]"
