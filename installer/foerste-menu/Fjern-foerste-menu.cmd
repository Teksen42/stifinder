@echo off
rem Ekstra: "Aabn i IntelliJ" i den foerste hoejreklikmenu i Windows 11. Forklaringen staar i foerste-menu.ps1.
setlocal
title Stifinder
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "%~dp0foerste-menu.ps1" -Fjern %*
set "kode=%errorlevel%"
echo.
echo   Tryk paa en tast for at lukke vinduet.
pause >nul
exit /b %kode%
