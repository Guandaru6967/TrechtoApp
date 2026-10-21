[CmdletBinding()]
param(
    [string]$ControllerUrl = "http://127.0.0.1:5088",
    [string]$AdminToken = $env:TRECHTO_TEST_ADMIN_TOKEN
)
$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($AdminToken)) { throw "Pass -AdminToken or set TRECHTO_TEST_ADMIN_TOKEN." }
Invoke-RestMethod -Uri ($ControllerUrl.TrimEnd('/') + "/api/agents") -Headers @{ "X-Admin-Token" = $AdminToken } | Format-Table DeviceId, DisplayName, InstanceMode, DefaultRole, HostName, Connected, LastSeenUtc -AutoSize
