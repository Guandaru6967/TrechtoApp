[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$RunId,
    [string]$ControllerUrl = "http://127.0.0.1:5088",
    [string]$AdminToken = $env:TRECHTO_TEST_ADMIN_TOKEN,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot "..\downloaded-reports"),
    [int]$PollSeconds = 5,
    [switch]$NoWait,
    [switch]$NoOpen
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($AdminToken)) { throw "Pass -AdminToken or set TRECHTO_TEST_ADMIN_TOKEN." }
$ControllerUrl = $ControllerUrl.TrimEnd('/')
$headers = @{ "X-Admin-Token" = $AdminToken }
$api = "$ControllerUrl/api/runs/$RunId"

while ($true) {
    $report = Invoke-RestMethod -Uri $api -Headers $headers -Method Get
    Write-Host ("Status: {0} | Steps: {1} | Issues: {2}" -f $report.status, $report.steps.Count, $report.issues.Count)
    if ($NoWait -or $report.status -in @("PASS", "FAIL", "PARTIAL")) { break }
    Start-Sleep -Seconds ([Math]::Max(1, $PollSeconds))
}

$runFolder = Join-Path $OutputDirectory $RunId
$artifactFolder = Join-Path $runFolder "artifacts"
New-Item -ItemType Directory -Force -Path $artifactFolder | Out-Null

# Download the JSON report and the rendered HTML with the required admin header.
$report | ConvertTo-Json -Depth 100 | Set-Content -LiteralPath (Join-Path $runFolder "$RunId-report.json") -Encoding UTF8
Invoke-WebRequest -Uri "$ControllerUrl/api/runs/$RunId/html" -Headers $headers -OutFile (Join-Path $runFolder "$RunId-report.html") -UseBasicParsing

$artifactPaths = @($report.steps | ForEach-Object { $_.screenshotPath } | Where-Object { $_ -and $_.StartsWith("artifacts/", [StringComparison]::OrdinalIgnoreCase) } | Sort-Object -Unique)
foreach ($relativePath in $artifactPaths) {
    $fileName = [IO.Path]::GetFileName($relativePath)
    if ([string]::IsNullOrWhiteSpace($fileName)) { continue }
    $uriPath = [Uri]::EscapeDataString($fileName)
    $targetPath = Join-Path $artifactFolder $fileName
    try {
        Invoke-WebRequest -Uri "$ControllerUrl/api/runs/$RunId/artifacts/$uriPath" -Headers $headers -OutFile $targetPath -UseBasicParsing
    }
    catch {
        Write-Warning "Could not download artifact '$relativePath': $($_.Exception.Message)"
    }
}

$htmlPath = Join-Path $runFolder "$RunId-report.html"
Write-Host "HTML report: $htmlPath"
Write-Host "JSON report: $(Join-Path $runFolder "$RunId-report.json")"
Write-Host "Screenshots: $artifactFolder"
if (-not $NoOpen) { Start-Process $htmlPath }
