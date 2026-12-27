@echo off
REM Xbox Ally X (XAX): one double-click. Asks Windows for permission once, then installs.
REM Everything here is quoted, so a folder with spaces or brackets ("New folder (3)") works.
setlocal
set "HERE=%~dp0"
if "%HERE:~-1%"=="\" set "HERE=%HERE:~0,-1%"

net session >nul 2>&1
if not errorlevel 1 goto :elevated

echo Asking Windows for permission to install Xbox Ally X...
powershell -NoProfile -ExecutionPolicy Bypass -Command "try { Start-Process -FilePath '%~f0' -Verb RunAs -ErrorAction Stop } catch { exit 1 }"
if errorlevel 1 (
  echo.
  echo Nothing was installed: the permission prompt was cancelled.
  echo Double-click install.cmd again and choose Yes.
  pause
  exit /b 1
)
exit /b 0

:elevated
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "%HERE%\install.ps1" -NoPause
set "CODE=%errorlevel%"
echo.
if not "%CODE%"=="0" (
  echo Install failed. The message above says what stopped it.
) else (
  echo Done. Open Xbox Game Bar and look for "Xbox Ally X" in the widgets list.
)
pause
exit /b %CODE%
