@echo off
rem Double-click to stop the Trasy backend. Data is kept; "docker compose -f compose.development.yaml down -v" would delete it.
cd /d "%~dp0"
docker compose -f compose.development.yaml down
pause
