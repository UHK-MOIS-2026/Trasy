#!/usr/bin/env bash
set -e

if [[ -n "${PORT:-}" ]]; then
    if [[ ! "$PORT" =~ ^[0-9]{1,5}$ ]] || (( 10#$PORT < 1 || 10#$PORT > 65535 )); then
        echo "PORT must be a number between 1 and 65535" >&2
        exit 1
    fi
    port=$((10#$PORT))
    # MCP calls use the same local listener unless explicitly configured.
    export Ai__McpEndpoint="${Ai__McpEndpoint:-http://127.0.0.1:${port}/mcp}"
    # An explicit URL takes precedence over ASPNETCORE_URLS and HTTP_PORTS.
    echo "Starting Trasy API on 0.0.0.0:$port (PORT)"
    exec dotnet Trasy.Api.dll --urls "http://0.0.0.0:$port"
fi

exec dotnet Trasy.Api.dll
