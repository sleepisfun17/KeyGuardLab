@echo off
setlocal EnableExtensions DisableDelayedExpansion
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "%~dp0publish.ps1"
set "publish_exit=%errorlevel%"
if /i not "%~1"=="--no-pause" pause
exit /b %publish_exit%
