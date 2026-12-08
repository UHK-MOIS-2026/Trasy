#!/usr/bin/env sh
# Shared, non-mutating prerequisite checks for verify.sh and doctor.sh.
TRASY_FAILURES=0
TRASY_WARNINGS=0

trasy_ok() { printf 'OK   %s\n' "$1"; }
trasy_warn() { TRASY_WARNINGS=$((TRASY_WARNINGS + 1)); printf 'WARN %s\n' "$1"; }
trasy_fail() { TRASY_FAILURES=$((TRASY_FAILURES + 1)); printf 'FAIL %s\n' "$1" >&2; }

trasy_optional_failure() {
    if [ "$1" = 1 ]; then trasy_fail "$2"; else trasy_warn "$2"; fi
}

trasy_check_dotnet() {
    if ! command -v "$TRASY_DOTNET" >/dev/null 2>&1; then
        trasy_fail '.NET: dotnet was not found. Install .NET SDK 10 or select its executable with --dotnet PATH.'
        return 1
    fi
    trasy_version=$("$TRASY_DOTNET" --version 2>/dev/null) || trasy_version=''
    if ! printf '%s\n' "$trasy_version" | grep -Eq '^10\.[0-9]+\.[0-9]+$'; then
        trasy_fail '.NET SDK: the selected dotnet does not resolve stable SDK 10.x from global.json. Check PATH or use --dotnet PATH.'
        return 1
    fi
    trasy_ok ".NET SDK: $trasy_version"
    trasy_runtimes=$("$TRASY_DOTNET" --list-runtimes 2>/dev/null) || trasy_runtimes=''
    trasy_runtime_ok=1
    for trasy_framework in Microsoft.NETCore.App Microsoft.AspNetCore.App; do
        if printf '%s\n' "$trasy_runtimes" | awk -v framework="$trasy_framework" '
            $1 == framework && $2 ~ /^10[.][0-9]+[.][0-9]+$/ && $3 ~ /^\[/ { found=1 }
            END { exit !found }'; then
            trasy_ok ".NET runtime: $trasy_framework 10.x"
        else
            trasy_fail ".NET runtime: $trasy_framework 10.x is missing from the selected installation. Install SDK 10 or select another dotnet executable."
            trasy_runtime_ok=0
        fi
    done
    [ "$trasy_runtime_ok" = 1 ]
}

trasy_check_docker() {
    if ! command -v docker >/dev/null 2>&1; then
        trasy_fail 'Docker: command not found. Install Docker Desktop and start its engine.'
        return 1
    fi
    if ! docker compose version >/dev/null 2>&1; then
        trasy_fail 'Docker Compose: plugin unavailable. Check your Docker Desktop installation.'
        return 1
    fi
    trasy_ok 'Docker Compose: available'
    if ! docker info >/dev/null 2>&1; then
        trasy_fail 'Docker engine: unavailable. Start Docker Desktop or check daemon/socket access.'
        return 1
    fi
    trasy_ok 'Docker engine: reachable'
    if ! docker compose -f compose.development.yaml config --quiet >/dev/null 2>&1; then
        trasy_fail 'Compose configuration: invalid or unreadable. Check compose.yaml and local variable syntax; do not publish expanded configuration containing secrets.'
        return 1
    fi
    # Placeholder is used only for syntax validation, never for starting services.
    if ! POSTGRES_PASSWORD=configuration-validation-only docker compose config --quiet >/dev/null 2>&1; then
        trasy_fail 'Production Compose configuration: invalid or unreadable.'
        return 1
    fi
    trasy_ok 'Development and production Compose configurations: valid'
}
