# Builds/tests the complete project without regenerating its API contract.
[CmdletBinding()]
param(
    [string]$DotnetPath = 'dotnet',
    [switch]$Help
)

if ($Help) {
    Write-Host @'
Usage: powershell -ExecutionPolicy Bypass -File .\verify.ps1 [-DotnetPath PATH]

Checks .NET 10 SDK/runtimes and Docker, builds Trasy.sln (Debug), then runs
the full test project, including the OpenAPI freshness check. Existing API,
database containers and Ollama need not be running; tests use Testcontainers.
This command never regenerates docs/openapi.json. UPDATE_OPENAPI=1 is rejected.
-DotnetPath PATH selects a dotnet executable from another installation.
'@
    exit 0
}

$ErrorActionPreference = 'Continue'
. (Join-Path $PSScriptRoot 'scripts/Check-Common.ps1')
$script:TrasyDotnet = $DotnetPath
Push-Location $PSScriptRoot
try {
    if ($env:UPDATE_OPENAPI -eq '1') {
        Write-TrasyFailure 'UPDATE_OPENAPI=1 would rewrite the contract. Unset it before verification; regenerate the contract separately.'
        exit 1
    }
    if (-not (Test-TrasyDotnet)) { exit 1 }
    if (-not (Test-TrasyDocker)) { exit 1 }
    Write-Host "`nBuilding solution (Debug)..."
    & $script:TrasyDotnet build Trasy.sln --configuration Debug --nologo --disable-build-servers -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) {
        Write-TrasyFailure 'Solution build failed; tests were not run.'
        exit 1
    }
    Write-Host "`nRunning all tests, including the OpenAPI freshness check..."
    & $script:TrasyDotnet test tests/Trasy.Tests/Trasy.Tests.csproj --configuration Debug --no-build --no-restore --nologo
    if ($LASTEXITCODE -ne 0) {
        Write-TrasyFailure 'Tests failed. Resolve the reported failure before treating this change as verified.'
        exit 1
    }
    Write-TrasyOk 'Verification complete: solution build and all tests passed.'
    exit 0
} finally {
    Pop-Location
}
