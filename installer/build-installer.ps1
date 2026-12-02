param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z]+([.-][0-9A-Za-z]+)*)?$')]
    [string] $Version,

    [string] $InnoCompiler = 'ISCC.exe'
)

$ErrorActionPreference = 'Stop'
$compiler = (Get-Command -Name $InnoCompiler -CommandType Application -ErrorAction Stop).Source
$publishDirectory = Join-Path $PSScriptRoot 'bin/publish'
$installerScript = Join-Path $PSScriptRoot 'KeyGuardLab.iss'

Push-Location (Join-Path $PSScriptRoot '..')
try {
    dotnet publish 'src/KeyGuard.App/KeyGuard.App.csproj' -c Release -r win-x64 `
        '-p:PublishProfile=win-x64-singlefile' "-p:Version=$Version" --output $publishDirectory
    if ($LASTEXITCODE -ne 0) {
        throw "KeyGuard Lab publish failed with exit code $LASTEXITCODE."
    }

    & $compiler "/DAppVersion=$Version" $installerScript
    if ($LASTEXITCODE -ne 0) {
        throw "Inno Setup compilation failed with exit code $LASTEXITCODE."
    }
}
finally {
    Pop-Location
}
