@echo off
rem Double-click to stop the Trasy backend. Data is kept; "docker compose down -v" would delete it.
cd /d "%~dp0"
docker compose down
pause
