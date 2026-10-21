param(
    [ValidateSet("win-x64", "win-arm64", "osx-x64", "osx-arm64")]
    [string]$Runtime = "win-x64",
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$Sign
)

$ErrorActionPreference = "Stop"
$project = Join-Path $PSScriptRoot "Trechto.TestAgent.csproj"
$output = Join-Path $PSScriptRoot "publish\$Runtime"
dotnet publish $project -c $Configuration -r $Runtime --self-contained true -p:PublishSingleFile=false -o $output
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }

if ($Sign) {
    if (-not $Runtime.StartsWith("win-", [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Authenticode signing is supported only for Windows executables."
    }
    & (Join-Path $PSScriptRoot "Properties\Sign-AgentExe.ps1") -ExePath (Join-Path $output "Trechto.TestAgent.exe") -TrustForCurrentUser
}

Write-Output "Published agent files: $output"
