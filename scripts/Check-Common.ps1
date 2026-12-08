# Shared, non-mutating prerequisite checks for verify.ps1 and doctor.ps1.
$script:TrasyFailures = 0
$script:TrasyWarnings = 0

function Write-TrasyOk([string]$Message) { Write-Host "OK   $Message" }
function Write-TrasyWarning([string]$Message) { $script:TrasyWarnings++; Write-Host "WARN $Message" }
function Write-TrasyFailure([string]$Message) { $script:TrasyFailures++; Write-Host "FAIL $Message" }
function Write-TrasyOptionalFailure([bool]$Required, [string]$Message) {
    if ($Required) { Write-TrasyFailure $Message } else { Write-TrasyWarning $Message }
}

function Invoke-TrasyNative([string]$Executable, [string[]]$Arguments) {
    try {
        $output = @(& $Executable @Arguments 2>$null)
        return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = $output }
    } catch {
        return [pscustomobject]@{ ExitCode = 127; Output = @() }
    }
}

function Test-TrasyDotnet {
    if (-not (Get-Command $script:TrasyDotnet -ErrorAction SilentlyContinue)) {
        Write-TrasyFailure '.NET: dotnet was not found. Install .NET SDK 10 or select its executable with -DotnetPath PATH.'
        return $false
    }
    $version = Invoke-TrasyNative $script:TrasyDotnet @('--version')
    $versionText = ($version.Output -join "`n").Trim()
    if ($version.ExitCode -ne 0 -or $versionText -notmatch '^10\.[0-9]+\.[0-9]+$') {
        Write-TrasyFailure '.NET SDK: the selected dotnet does not resolve stable SDK 10.x from global.json. Check PATH or use -DotnetPath PATH.'
        return $false
    }
    Write-TrasyOk ".NET SDK: $versionText"
    $runtimes = Invoke-TrasyNative $script:TrasyDotnet @('--list-runtimes')
    $runtimeText = $runtimes.Output -join "`n"
    $ready = $runtimes.ExitCode -eq 0
    foreach ($framework in @('Microsoft.NETCore.App', 'Microsoft.AspNetCore.App')) {
        if ($runtimeText -match ('(?m)^' + [regex]::Escape($framework) + ' 10\.[0-9]+\.[0-9]+ \[')) {
            Write-TrasyOk ".NET runtime: $framework 10.x"
        } else {
            Write-TrasyFailure ".NET runtime: $framework 10.x is missing from the selected installation. Install SDK 10 or select another dotnet executable."
            $ready = $false
        }
    }
    return $ready
}

function Test-TrasyDocker {
    if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
        Write-TrasyFailure 'Docker: command not found. Install Docker Desktop and start its engine.'
        return $false
    }
    if ((Invoke-TrasyNative docker @('compose', 'version')).ExitCode -ne 0) {
        Write-TrasyFailure 'Docker Compose: plugin unavailable. Check your Docker Desktop installation.'
        return $false
    }
    Write-TrasyOk 'Docker Compose: available'
    if ((Invoke-TrasyNative docker @('info')).ExitCode -ne 0) {
        Write-TrasyFailure 'Docker engine: unavailable. Start Docker Desktop or check daemon/socket access.'
        return $false
    }
    Write-TrasyOk 'Docker engine: reachable'
    if ((Invoke-TrasyNative docker @('compose', '-f', 'compose.development.yaml', 'config', '--quiet')).ExitCode -ne 0) {
        Write-TrasyFailure 'Compose configuration: invalid or unreadable. Check compose.yaml and local variable syntax; do not publish expanded configuration containing secrets.'
        return $false
    }
    # This child-command placeholder validates syntax without requiring a production secret.
    $originalPassword = $env:POSTGRES_PASSWORD
    try {
        $env:POSTGRES_PASSWORD = 'configuration-validation-only'
        $productionConfig = Invoke-TrasyNative docker @('compose', 'config', '--quiet')
    }
    finally { $env:POSTGRES_PASSWORD = $originalPassword }
    if ($productionConfig.ExitCode -ne 0) {
        Write-TrasyFailure 'Production Compose configuration: invalid or unreadable.'
        return $false
    }
    Write-TrasyOk 'Development and production Compose configurations: valid'
    return $true
}
