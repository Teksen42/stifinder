@echo off
rem Dobbeltklik for at installere Stifinder. "Installer.cmd -Proev" viser, hvad der ville ske, uden at goere det.
setlocal
title Stifinder
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\installer.ps1" %*
set "kode=%errorlevel%"
echo.
echo   Tryk paa en tast for at lukke vinduet.
pause >nul
exit /b %kode%
