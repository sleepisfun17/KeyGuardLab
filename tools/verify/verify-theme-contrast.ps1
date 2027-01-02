param(
    [string]$ThemePath = (Join-Path $PSScriptRoot '..\..\src\KeyGuard.App\Theme.xaml')
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path $ThemePath)) {
    throw "Theme.xaml not found at: $ThemePath"
}

$xml = [xml](Get-Content -Raw -Path $ThemePath)
$brushes = @{}

foreach ($node in $xml.ResourceDictionary.SolidColorBrush) {
    $key = $node.Key
    $color = $node.Color
    if ($key -and $color) {
        $brushes[$key] = $color
    }
}

function ConvertFrom-Hex([string]$hex) {
    $h = $hex.TrimStart('#')
    if ($h.Length -eq 8) {
        # Skip alpha for opaque surface/foreground checks
        $h = $h.Substring(2)
    }
    if ($h.Length -ne 6) {
        throw "Unsupported hex color: $hex"
    }
    return @{
        R = [Convert]::ToInt32($h.Substring(0, 2), 16)
        G = [Convert]::ToInt32($h.Substring(2, 2), 16)
        B = [Convert]::ToInt32($h.Substring(4, 2), 16)
    }
}

function Get-RelativeLuminance($rgb) {
    $channels = @($rgb.R, $rgb.G, $rgb.B) | ForEach-Object {
        $c = $_ / 255.0
        if ($c -le 0.03928) { $c / 12.92 } else { [Math]::Pow(($c + 0.055) / 1.055, 2.4) }
    }
    return 0.2126 * $channels[0] + 0.7152 * $channels[1] + 0.0722 * $channels[2]
}

function Get-ContrastRatio([string]$fgHex, [string]$bgHex) {
    $l1 = Get-RelativeLuminance (ConvertFrom-Hex $fgHex)
    $l2 = Get-RelativeLuminance (ConvertFrom-Hex $bgHex)
    $lighter = [Math]::Max($l1, $l2)
    $darker = [Math]::Min($l1, $l2)
    return ($lighter + 0.05) / ($darker + 0.05)
}

$checks = @(
    @{ Fg = 'TextBrush'; Bg = 'PanelBrush'; Min = 4.5; Label = 'Primary text on panel' },
    @{ Fg = 'TextBrush'; Bg = 'WindowBrush'; Min = 4.5; Label = 'Primary text on window' },
    @{ Fg = 'TextBrush'; Bg = 'InsetBrush'; Min = 4.5; Label = 'Primary text on inset' },
    @{ Fg = 'MutedBrush'; Bg = 'PanelBrush'; Min = 4.5; Label = 'Muted text on panel' },
    @{ Fg = 'MutedBrush'; Bg = 'WindowBrush'; Min = 4.5; Label = 'Muted text on window' },
    @{ Fg = 'AccentBrush'; Bg = 'PanelBrush'; Min = 4.5; Label = 'Accent on panel' },
    @{ Fg = 'AccentBrush'; Bg = 'SelectedBrush'; Min = 4.5; Label = 'Accent on selected segment' },
    @{ Fg = 'GetsThroughBrush'; Bg = 'PanelBrush'; Min = 4.5; Label = 'Chatter that gets through on panel' },
    @{ Fg = 'DebounceSuggestionBrush'; Bg = 'PanelBrush'; Min = 4.5; Label = 'Debounce suggestion on panel' },
    @{ Fg = 'DebounceActiveBrush'; Bg = 'PanelBrush'; Min = 4.5; Label = 'Debounce active on panel' },
    @{ Fg = 'WarningBrush'; Bg = 'StatusSurfaceBrush'; Min = 4.5; Label = 'Warning on status surface' },
    @{ Fg = 'TextBrush'; Bg = 'Heat0Brush'; Min = 4.5; Label = 'Key text on Heat0' },
    @{ Fg = 'TextBrush'; Bg = 'Heat1Brush'; Min = 4.5; Label = 'Key text on Heat1' },
    @{ Fg = 'TextBrush'; Bg = 'Heat2Brush'; Min = 4.5; Label = 'Key text on Heat2' },
    @{ Fg = 'TextBrush'; Bg = 'Heat3Brush'; Min = 4.5; Label = 'Key text on Heat3' },
    @{ Fg = 'HeatDarkTextBrush'; Bg = 'Heat4Brush'; Min = 4.5; Label = 'Key text on Heat4' },
    @{ Fg = 'HeatDarkTextBrush'; Bg = 'Heat5Brush'; Min = 4.5; Label = 'Key text on Heat5' },
    @{ Fg = 'HeatDarkTextBrush'; Bg = 'Heat6Brush'; Min = 4.5; Label = 'Key text on Heat6' },
    @{ Fg = 'OverlayTextBrush'; Bg = 'OverlayKeyBrush'; Min = 4.5; Label = 'Overlay text on key' },
    @{ Fg = 'HeatDarkTextBrush'; Bg = 'OverlayPressedBrush'; Min = 4.5; Label = 'Overlay text on pressed key' },
    @{ Fg = 'HeatDarkTextBrush'; Bg = 'AccentBrush'; Min = 4.5; Label = 'Overlay text on blocked key' }
)

$failures = 0
foreach ($c in $checks) {
    if (-not $brushes.ContainsKey($c.Fg)) { throw "Missing brush: $($c.Fg)" }
    if (-not $brushes.ContainsKey($c.Bg)) { throw "Missing brush: $($c.Bg)" }

    $ratio = Get-ContrastRatio $brushes[$c.Fg] $brushes[$c.Bg]
    $rounded = [Math]::Round($ratio, 2)
    $ok = $ratio -ge $c.Min
    $status = if ($ok) { 'PASS' } else { 'FAIL'; $failures++ }
    Write-Host ("[{0}] {1,-32} {2} ({3}) on {4} ({5}) -> {6}:1 (min {7}:1)" -f $status, $c.Label, $c.Fg, $brushes[$c.Fg], $c.Bg, $brushes[$c.Bg], $rounded, $c.Min)
}

if ($failures -gt 0) {
    throw "$failures contrast check(s) failed."
}

Write-Host "All $($checks.Count) contrast checks passed."
