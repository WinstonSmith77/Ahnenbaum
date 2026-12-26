@echo off
rem Starts Ahnenbaum and opens it in the browser. Closing this window ends it.
rem The app finds its styles and scripts only from its own folder.
title Ahnenbaum
cd /d "%~dp0app" || exit /b 1
set "URL=http://localhost:5096"
start "" /b powershell -NoProfile -Command "foreach ($i in 1..60) { try { Invoke-WebRequest $env:URL -UseBasicParsing | Out-Null; Start-Process $env:URL; break } catch { Start-Sleep 1 } }"
Ahnenbaum.Web.exe --urls %URL%
if errorlevel 1 pause
