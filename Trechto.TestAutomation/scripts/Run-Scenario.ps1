[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$ScenarioFile,
    [string]$ControllerUrl = "http://127.0.0.1:5088",
    [string]$AdminToken = $env:TRECHTO_TEST_ADMIN_TOKEN
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($AdminToken)) {
    throw "Pass -AdminToken or set TRECHTO_TEST_ADMIN_TOKEN."
}
if (-not (Test-Path -LiteralPath $ScenarioFile)) {
    throw "Scenario file not found: $ScenarioFile"
}

$headers = @{ "X-Admin-Token" = $AdminToken }
$body = Get-Content -LiteralPath $ScenarioFile -Raw -Encoding UTF8
$response = Invoke-RestMethod -Method Post -Uri ($ControllerUrl.TrimEnd('/') + "/api/scenarios/run") -Headers $headers -ContentType "application/json" -Body $body
Write-Host "Run ID       : $($response.runId)"
Write-Host "Status       : $($response.status)"
Write-Host "Report API   : $ControllerUrl$($response.reportUrl)"
Write-Host "Download, wait for completion, and open HTML report:"
Write-Host ".\scripts\Get-RunReport.ps1 -RunId $($response.runId) -ControllerUrl $ControllerUrl -AdminToken <admin-token>"
