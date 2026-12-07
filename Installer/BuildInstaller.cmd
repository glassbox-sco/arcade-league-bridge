@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0BuildInstaller.ps1" %*
if errorlevel 1 (
  echo.
  echo Installer build failed. See the error above.
  pause
  exit /b 1
)
echo.
echo Installer build completed.
pause
