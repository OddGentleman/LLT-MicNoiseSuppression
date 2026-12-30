@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-NoiseSuppression.ps1" -Uninstall %*
pause
