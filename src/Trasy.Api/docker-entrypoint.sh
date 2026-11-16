#!/usr/bin/env bash
set -e

if [[ -n "${PORT:-}" ]]; then
    if [[ ! "$PORT" =~ ^[0-9]+$ ]] || (( 10#$PORT < 1 || 10#$PORT > 65535 )); then
        echo "PORT must be a number between 1 and 65535" >&2
        exit 1
    fi
    export ASPNETCORE_HTTP_PORTS="$PORT"
    # MCP calls use the same local listener unless explicitly configured.
    export Ai__McpEndpoint="${Ai__McpEndpoint:-http://127.0.0.1:${PORT}/mcp}"
fi

exec dotnet Trasy.Api.dll
