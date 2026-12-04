$ErrorActionPreference = 'Stop'

Push-Location -LiteralPath $PSScriptRoot
try {
    $publishDirectory = Join-Path $PSScriptRoot 'src/KeyGuard.App/bin/Release/net10.0-windows/win-x64/phase3-publish'
    $publishedExe = Join-Path $publishDirectory 'KeyGuard.App.exe'
    $stagingDirectory = Join-Path $publishDirectory ('.staging-' + [Guid]::NewGuid().ToString('N'))
    $stagedExe = Join-Path $stagingDirectory 'KeyGuard.App.exe'

    dotnet publish 'src/KeyGuard.App/KeyGuard.App.csproj' -c Release -r win-x64 `
        '-p:PublishProfile=win-x64-singlefile' --output $stagingDirectory
    if ($LASTEXITCODE -ne 0) {
        throw "Publish failed with exit code $LASTEXITCODE."
    }
    if (-not (Test-Path -LiteralPath $stagedExe -PathType Leaf)) {
        throw 'Publish completed without KeyGuard.App.exe.'
    }

    $runningCopies = Get-Process -Name 'KeyGuard.App' -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq $publishedExe }
    foreach ($process in $runningCopies) {
        $exitSignal = $null
        if (-not [Threading.EventWaitHandle]::TryOpenExisting(
                "Local\KeyGuardLab.PublishExit.$($process.Id)",
                [Security.AccessControl.EventWaitHandleRights]::Modify, [ref]$exitSignal)) {
            if ($process.HasExited) { continue }
            throw 'The running copy cannot receive the publish exit request. Choose Exit in its tray menu and rerun publish.bat.'
        }

        Write-Host 'Closing the running KeyGuard Lab copy...'
        try {
            if (-not $exitSignal.Set()) {
                throw 'Could not request a clean exit from KeyGuard Lab.'
            }
        }
        finally {
            $exitSignal.Dispose()
        }
        if (-not $process.WaitForExit(10000)) {
            throw 'KeyGuard Lab did not exit within 10 seconds. Choose Exit in its tray menu and rerun publish.bat.'
        }
    }

    if (Test-Path -LiteralPath $publishedExe) {
        [IO.File]::Replace($stagedExe, $publishedExe, [NullString]::Value)
    }
    else {
        [IO.File]::Move($stagedExe, $publishedExe)
    }

    $shortcutPath = Join-Path $PSScriptRoot 'KeyGuard Lab.lnk'
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($shortcutPath)
    $shortcut.TargetPath = $publishedExe
    $shortcut.WorkingDirectory = $publishDirectory
    $shortcut.Save()

    Write-Host "Published: $publishedExe"
    Write-Host "Shortcut: $shortcutPath"
}
finally {
    if ($stagingDirectory -and (Test-Path -LiteralPath $stagingDirectory)) {
        $stagingPath = (Resolve-Path -LiteralPath $stagingDirectory).ProviderPath
        $publishPath = (Resolve-Path -LiteralPath $publishDirectory).ProviderPath
        if ([IO.Path]::GetDirectoryName($stagingPath) -eq $publishPath) {
            Remove-Item -LiteralPath $stagingPath -Recurse -Force
        }
    }
    Pop-Location
}
