@echo off
rem Dobbeltklik for at installere Stifinder. "Installer.cmd -Proev" viser, hvad der ville ske, uden at goere det.
setlocal
title Stifinder
if not exist "%~dp0installer\installer.ps1" (
  echo.
  echo   Pak hele ZIP-filen ud foerst: hoejreklik paa den, og vaelg "Pak alle ud".
  echo   Dobbeltklik saa paa Installer.cmd i den nye mappe. Intet er aendret.
  echo.
  echo   Tryk paa en tast for at lukke vinduet.
  pause >nul
  exit /b 1
)
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\installer.ps1" %*
set "kode=%errorlevel%"
echo.
echo   Tryk paa en tast for at lukke vinduet.
pause >nul
exit /b %kode%
