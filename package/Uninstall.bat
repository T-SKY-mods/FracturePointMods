@echo off
rem Removes all Fracture Point MODs right away (no questions). Mod data and MelonLoader are kept.
if not exist "%~dp0Installer\uninstall.ps1" (
  echo Please extract the whole zip first, then run this file from the extracted folder.
  echo.
  pause
  exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Installer\uninstall.ps1" %*
echo.
pause
