@echo off
cd /d "%~dp0"
start "" powershell.exe -NoProfile -Command "& '%~dp0app.ps1'"
