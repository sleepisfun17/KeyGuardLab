@echo off
setlocal EnableExtensions DisableDelayedExpansion
pushd "%~dp0" || exit /b 1

set "publish_dir=src\KeyGuard.App\bin\Release\net10.0-windows\win-x64\phase3-publish"
dotnet publish "src\KeyGuard.App\KeyGuard.App.csproj" -c Release -r win-x64 -p:PublishProfile=win-x64-singlefile --output "%publish_dir%"
set "publish_exit=%errorlevel%"
if not "%publish_exit%"=="0" (
    echo Publish failed with exit code %publish_exit%. 1>&2
    goto finish
)

if not exist "%publish_dir%\KeyGuard.App.exe" (
    echo Publish completed without KeyGuard.App.exe. 1>&2
    set "publish_exit=1"
    goto finish
)

for %%F in ("%publish_dir%\KeyGuard.App.exe") do set "KEYGUARD_PUBLISHED_EXE=%%~fF"
set "KEYGUARD_PUBLISH_SHORTCUT=%~dp0KeyGuard Lab.lnk"
powershell.exe -NoProfile -NonInteractive -Command ^
    "$ErrorActionPreference = 'Stop';" ^
    "$shell = New-Object -ComObject WScript.Shell;" ^
    "$shortcut = $shell.CreateShortcut($env:KEYGUARD_PUBLISH_SHORTCUT);" ^
    "$shortcut.TargetPath = $env:KEYGUARD_PUBLISHED_EXE;" ^
    "$shortcut.WorkingDirectory = [IO.Path]::GetDirectoryName($shortcut.TargetPath);" ^
    "$shortcut.Save()"
set "publish_exit=%errorlevel%"
if not "%publish_exit%"=="0" (
    echo Published the executable, but shortcut creation failed. 1>&2
    goto finish
)

echo Published: "%KEYGUARD_PUBLISHED_EXE%"
echo Shortcut: "%KEYGUARD_PUBLISH_SHORTCUT%"

:finish
popd
if /i not "%~1"=="--no-pause" pause
exit /b %publish_exit%
