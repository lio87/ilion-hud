@echo off
REM Wrapper so the install can be started without typing a PowerShell command.
REM If scripts are blocked by policy this fails; docs\BUILD.md has the manual route.
setlocal
set PS=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe
"%PS%" -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
if errorlevel 1 (
  echo.
  echo Install failed. See docs\BUILD.md, section "Install without PowerShell".
  pause
)
endlocal
