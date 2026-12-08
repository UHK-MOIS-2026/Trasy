#!/usr/bin/env sh
# Stops the Trasy backend. Data is kept; "docker compose -f compose.development.yaml down -v" would delete it.
cd "$(dirname "$0")" && docker compose -f compose.development.yaml down
