@echo off
setlocal
cd /d "%~dp0"
echo Building StockWeb. Please wait...
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\publish_root.ps1"
if errorlevel 1 (
  echo.
  echo Publish failed. See the error above.
) else (
  echo.
  echo Publish complete. Double-click StockWeb.exe to start.
)
pause
endlocal
