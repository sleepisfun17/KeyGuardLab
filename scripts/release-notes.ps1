# Writes the release notes for one version: its CHANGELOG.md section plus the unsigned-installer note.
# Used by .github/workflows/release.yml. Preview locally: pwsh scripts/release-notes.ps1 -Version 0.1.3
param([Parameter(Mandatory)][string] $Version)

$ErrorActionPreference = 'Stop'
$lines = Get-Content -Encoding utf8 (Join-Path $PSScriptRoot '../CHANGELOG.md')
$start = [Array]::IndexOf([string[]]$lines, "## [$Version]")
if ($start -lt 0) { throw "CHANGELOG.md has no '## [$Version]' section." }

$section = foreach ($line in $lines | Select-Object -Skip ($start + 1)) {
    if ($line -like '## *') { break }
    $line
}
$body = ($section -join "`n").Trim()
if (-not $body) { throw "The '## [$Version]' section in CHANGELOG.md is empty." }

"$body`n`nThe installer is not code-signed, so Windows SmartScreen may warn."
