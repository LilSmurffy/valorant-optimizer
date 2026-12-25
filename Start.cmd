@echo off
rem Double-click for the menu. Options are passed on, for example: Start.cmd -Action Check
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Valorant-Optimizer.ps1" %*
exit /b %errorlevel%
