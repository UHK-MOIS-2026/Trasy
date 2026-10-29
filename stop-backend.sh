#!/usr/bin/env sh
# Stops the Trasy backend. Data is kept; "docker compose down -v" would delete it.
cd "$(dirname "$0")" && docker compose down
