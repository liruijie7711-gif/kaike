@echo off
title Create Desktop Shortcut
cd /d "%~dp0"
powershell -NoProfile -Command "$d=[Environment]::GetFolderPath('Desktop'); $n=[string][char]0x5F00+[char]0x58F3+' '+[char]0x00B7+' ncm '+[char]0x89E3+[char]0x7801; $l=Join-Path $d ($n+'.lnk'); $s=(New-Object -ComObject WScript.Shell).CreateShortcut($l); $s.TargetPath=(Join-Path (Get-Location).Path 'start.bat'); $s.WorkingDirectory=(Get-Location).Path; $s.IconLocation=(Join-Path (Get-Location).Path 'app.ico'); $s.Description='KAIKE NCM DECODER'; $s.Save(); Write-Host ''; Write-Host 'Desktop shortcut created.'"
if errorlevel 1 echo Failed. Manual: right-click start.bat - Send to - Desktop shortcut
echo.
pause