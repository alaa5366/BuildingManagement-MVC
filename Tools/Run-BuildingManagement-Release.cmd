@echo off
setlocal
where pwsh.exe >nul 2>nul
if %errorlevel%==0 (
  start "BuildingManagement Release Center" pwsh.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -STA -File "%~dp0BuildingManagement-Release-GUI.ps1" %*
) else (
  start "BuildingManagement Release Center" powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -STA -File "%~dp0BuildingManagement-Release-GUI.ps1" %*
)
endlocal
