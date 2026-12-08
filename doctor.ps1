# Read-only diagnosis. Never starts services, installs software or changes data.
[CmdletBinding()]
param(
    [string]$DotnetPath = 'dotnet',
    [string]$ApiUrl = 'http://localhost:5073',
    [string]$OllamaUrl = 'http://localhost:11434',
    [string]$Model = 'qwen3:8b',
    [string]$ComposeFile = 'compose.development.yaml',
    [switch]$RequireBackend,
    [switch]$RequireAi,
    [switch]$Help
)

if ($Help) {
    Write-Host @'
Usage: powershell -ExecutionPolicy Bypass -File .\doctor.ps1 [-DotnetPath PATH]
       [-RequireBackend] [-RequireAi] [-ApiUrl URL] [-OllamaUrl URL] [-Model NAME]

Checks SDK/runtimes, Docker/Compose, database readiness, API /health,
the model in Ollama /api/tags, and the running API's recorded routing selection.
No inference, external ORS request, installation, startup or data change occurs.
HTTP probes run from this host and have a 5-second limit; they do not prove
backend-to-Ollama connectivity. URLs are host-accessible base URLs.

Default missing/stopped runtime services are WARN. -RequireBackend makes
missing DB/API a failure; -RequireAi makes missing Ollama/model a failure.
Flags can be combined. Toolchain/Docker/configuration failures always exit 1.
Exit 0 may contain warnings: inspect the summary. Invalid arguments are rejected.
Defaults: API localhost:5073, Ollama localhost:11434, model qwen3:8b.
'@
    exit 0
}

$ErrorActionPreference = 'Continue'
. (Join-Path $PSScriptRoot 'scripts/Check-Common.ps1')
$script:TrasyDotnet = $DotnetPath
foreach ($address in @($ApiUrl, $OllamaUrl)) {
    $parsedAddress = $null
    if (-not [Uri]::TryCreate($address, [UriKind]::Absolute, [ref]$parsedAddress) -or $parsedAddress.Scheme -notin @('http', 'https')) {
        Write-TrasyFailure 'API and Ollama addresses must be HTTP(S) base URLs.'
        exit 2
    }
}
if ($Model -notmatch '^[A-Za-z0-9_.:/@-]+$') {
    Write-TrasyFailure 'Model contains unsupported characters.'
    exit 2
}

Push-Location $PSScriptRoot
try {
    $null = Test-TrasyDotnet
    $dockerReady = Test-TrasyDocker
    $apiRunning = $false
    if ($dockerReady) {
        $services = Invoke-TrasyNative docker @('compose', '-f', $ComposeFile, 'ps', '--status', 'running', '--services')
        if ($services.ExitCode -ne 0) {
            Write-TrasyFailure 'Compose service status: command failed; database and container state are UNKNOWN.'
        } else {
            if ($services.Output -contains 'db' -and
                (Invoke-TrasyNative docker @('compose', '-f', $ComposeFile, 'exec', '-T', 'db', 'pg_isready', '-U', 'trasy', '-d', 'trasy')).ExitCode -eq 0) {
                Write-TrasyOk 'Database: Compose db accepts connections'
            } else {
                Write-TrasyOptionalFailure $RequireBackend.IsPresent 'Database: Compose db is stopped or not ready. Start the backend using the README instructions.'
            }
            $apiRunning = $services.Output -contains 'api'
        }
    } else {
        Write-TrasyOptionalFailure $RequireBackend.IsPresent 'Database: UNKNOWN; Docker/Compose prerequisites did not pass.'
    }

    try {
        $health = Invoke-WebRequest -Uri ($ApiUrl.TrimEnd('/') + '/health') -UseBasicParsing -TimeoutSec 5 -ErrorAction Stop
        if ([int]$health.StatusCode -eq 200 -and $health.Content.Trim() -ceq 'Healthy') {
            Write-TrasyOk 'API: /health returned Healthy'
        } else { throw 'Unexpected health response.' }
    } catch {
        Write-TrasyOptionalFailure $RequireBackend.IsPresent 'API: /health is unavailable or did not return Healthy.'
    }
    try {
        $tags = Invoke-RestMethod -Uri ($OllamaUrl.TrimEnd('/') + '/api/tags') -TimeoutSec 5 -ErrorAction Stop
        if ($tags.models -isnot [Array] -or @($tags.models | Where-Object { $_ -isnot [pscustomobject] -or $_.name -isnot [string] }).Count -gt 0) {
            Write-TrasyOptionalFailure $RequireAi.IsPresent 'Ollama: UNKNOWN; /api/tags did not return a recognized models array.'
        } elseif (@($tags.models | Where-Object { $_.name -ceq $Model }).Count -gt 0) {
            Write-TrasyOk "Ollama: model $Model is available (host probe only)"
        } else {
            Write-TrasyOptionalFailure $RequireAi.IsPresent 'Ollama: expected model not found. Check the model name and download it using Ollama.'
        }
    } catch {
        Write-TrasyOptionalFailure $RequireAi.IsPresent 'Ollama: /api/tags is unavailable.'
    }

    $routing = ''
    if ($apiRunning) {
        $logs = Invoke-TrasyNative docker @('compose', '-f', $ComposeFile, 'logs', '--no-color', '--tail', '200', 'api')
        if ($logs.ExitCode -eq 0) {
            foreach ($line in $logs.Output) {
                if ($line -match 'Route generator: OpenRouteServiceRouteGenerator\s*$') { $routing = 'ORS' }
                if ($line -match 'Route generator: SyntheticLoopRouteGenerator\s*$') { $routing = 'DEMO' }
            }
        }
    }
    switch ($routing) {
        'ORS' { Write-TrasyOk 'Routing: ORS selected by the running Compose API; no external request was made' }
        'DEMO' { Write-TrasyWarning 'Routing: demo loops selected by the running Compose API; real roads are not used' }
        default { Write-TrasyWarning 'Routing: UNKNOWN; no routing selection found for a running Compose API' }
    }
    Write-Host "`nDiagnosis: $script:TrasyFailures failure(s), $script:TrasyWarnings warning(s). No services or data were changed."
    if ($script:TrasyFailures -gt 0) { exit 1 }
    exit 0
} finally {
    Pop-Location
}
