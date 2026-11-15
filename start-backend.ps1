# Starts the whole Trasy backend (PostgreSQL/PostGIS + API) in Docker.
# Humans: double-click start-backend.cmd. Agents/terminal: powershell -ExecutionPolicy Bypass -File .\start-backend.ps1
# Native commands are checked via $LASTEXITCODE (PowerShell 5.1 would turn their stderr output into errors otherwise).
$ErrorActionPreference = 'Continue'
Set-Location $PSScriptRoot

function Fail([string]$message) {
    Write-Host ""
    Write-Host "ERROR: $message" -ForegroundColor Red
    exit 1
}

function Test-DockerRunning {
    docker info *> $null
    return $LASTEXITCODE -eq 0
}

if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    Fail "Docker is not installed. Install Docker Desktop from https://www.docker.com/products/docker-desktop/ , start it once, then run this script again."
}

if (-not (Test-DockerRunning)) {
    $desktop = Join-Path $env:ProgramFiles 'Docker\Docker\Docker Desktop.exe'
    if (-not (Test-Path $desktop)) { Fail "Docker is installed but not running. Start Docker Desktop and run this script again." }

    Write-Host "Starting Docker Desktop (this can take a minute)..."
    Start-Process $desktop
    $deadline = (Get-Date).AddMinutes(3)
    while (-not (Test-DockerRunning)) {
        if ((Get-Date) -gt $deadline) { Fail "Docker Desktop did not start within 3 minutes. Open it manually, wait until it says 'Engine running', then run this script again." }
        Start-Sleep -Seconds 3
    }
}

Write-Host "Building and starting database + API (first run downloads images, ~2-5 minutes)..."
docker compose -f compose.development.yaml up -d --build --wait
if ($LASTEXITCODE -ne 0) {
    Write-Host ""
    Write-Host "Last API log lines:" -ForegroundColor Yellow
    docker compose -f compose.development.yaml logs --tail 40 api
    Fail "Backend did not start. Common causes: port 5073 or 5433 is already used by another program, or Docker has too little memory. See the log above."
}

Write-Host ""
Write-Host "Backend is running." -ForegroundColor Green
Write-Host "  API:            http://localhost:5073"
Write-Host "  Swagger (docs): http://localhost:5073/swagger"
Write-Host "  Demo login:     demo@trasy.demo / Demo123!  (also anna@trasy.demo, petr@trasy.demo)"
Write-Host "  Stop:           stop-backend.cmd   (or: docker compose -f compose.development.yaml down)"
Write-Host "  Logs:           docker compose -f compose.development.yaml logs -f api"
