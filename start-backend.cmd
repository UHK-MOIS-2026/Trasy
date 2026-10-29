@echo off
rem Double-click to start the Trasy backend (database + API) in Docker.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0start-backend.ps1"
pause
