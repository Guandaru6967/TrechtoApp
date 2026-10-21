param(
    [switch]$TrustForCurrentUser
)

$ErrorActionPreference = "Stop"
$subject = "CN=Trechto Test Agent Development"
$properties = $PSScriptRoot
$certificateFile = Join-Path $properties "TrechtoTestAgent-Dev.cer"
$certificate = Get-ChildItem Cert:\CurrentUser\My |
    Where-Object { $_.Subject -eq $subject -and $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date) } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

if (-not $certificate) {
    $certificate = New-SelfSignedCertificate `
        -Subject $subject `
        -Type CodeSigningCert `
        -CertStoreLocation Cert:\CurrentUser\My `
        -KeyAlgorithm RSA `
        -KeyLength 3072 `
        -HashAlgorithm SHA256 `
        -NotAfter (Get-Date).AddYears(3)
}

Export-Certificate -Cert $certificate -FilePath $certificateFile -Force | Out-Null

if ($TrustForCurrentUser) {
    foreach ($store in @("Root", "TrustedPublisher", "TrustedPeople")) {
        & certutil.exe -user -addstore $store $certificateFile | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Could not trust the development certificate in the current user's $store store." }
    }
}

Write-Output "Development certificate: $certificateFile"
Write-Output "Subject: $($certificate.Subject)"
Write-Output "Thumbprint: $($certificate.Thumbprint)"
Write-Output "Private signing key remains in Cert:\CurrentUser\My; only the public certificate is exported."
