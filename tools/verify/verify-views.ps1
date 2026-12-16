param(
    [string]$BinDir = (Join-Path $PSScriptRoot '..\..\src\KeyGuard.App\bin\x64\Release\net10.0-windows'),
    [string]$OutDir = (Join-Path $PSScriptRoot 'out')
)

$ErrorActionPreference = 'Stop'

$binFull = (Resolve-Path $BinDir).Path
$appDll = Join-Path $binFull 'KeyGuard.App.dll'
if (-not (Test-Path $appDll)) {
    throw "KeyGuard.App.dll not found at $appDll. Run 'dotnet build -c Release' first."
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

if ([System.Threading.Thread]::CurrentThread.GetApartmentState() -ne [System.Threading.ApartmentState]::STA) {
    throw "This script must be run in STA mode: pwsh -STA -File tools\verify\verify-views.ps1"
}

[AppDomain]::CurrentDomain.SetData('APP_CONTEXT_BASE_DIRECTORY', $binFull)

$null = [System.Reflection.Assembly]::LoadFrom((Join-Path $binFull 'KeyGuard.Core.dll'))
$null = [System.Reflection.Assembly]::LoadFrom((Join-Path $binFull 'Wpf.Ui.dll'))
$appAsm = [System.Reflection.Assembly]::LoadFrom($appDll)

if (-not [System.Windows.Application]::Current) {
    $app = [System.Windows.Application]::new()
    $app.ShutdownMode = [System.Windows.ShutdownMode]::OnExplicitShutdown

    $themesUri = [Uri]::new('pack://application:,,,/Wpf.Ui;component/Resources/Theme/Dark.xaml', [UriKind]::Absolute)
    $themesDict = [System.Windows.ResourceDictionary]::new()
    $themesDict.Source = $themesUri
    $app.Resources.MergedDictionaries.Add($themesDict)

    $controlsUri = [Uri]::new('pack://application:,,,/Wpf.Ui;component/Resources/Wpf.Ui.xaml', [UriKind]::Absolute)
    $controlsDict = [System.Windows.ResourceDictionary]::new()
    $controlsDict.Source = $controlsUri
    $app.Resources.MergedDictionaries.Add($controlsDict)

    $themeUri = [Uri]::new('pack://application:,,,/KeyGuard.App;component/Theme.xaml', [UriKind]::Absolute)
    $themeDict = [System.Windows.ResourceDictionary]::new()
    $themeDict.Source = $themeUri
    $app.Resources.MergedDictionaries.Add($themeDict)
}

function Save-VisualPng([System.Windows.FrameworkElement]$element, [double]$width, [double]$height, [string]$fileName) {
    $element.Width = $width
    $element.Height = $height
    $element.Measure([System.Windows.Size]::new($width, $height))
    $element.Arrange([System.Windows.Rect]::new(0, 0, $width, $height))
    $element.UpdateLayout()

    $w = [int][Math]::Ceiling($element.ActualWidth)
    $h = [int][Math]::Ceiling($element.ActualHeight)
    if ($w -le 0 -or $h -le 0) {
        throw "Rendered element $fileName has invalid size ${w}x${h}"
    }

    $rtb = [System.Windows.Media.Imaging.RenderTargetBitmap]::new($w, $h, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $rtb.Render($element)

    $encoder = [System.Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($rtb))

    $outPath = Join-Path $OutDir $fileName
    $fs = [System.IO.File]::Open($outPath, [System.IO.FileMode]::Create)
    try {
        $encoder.Save($fs)
    }
    finally {
        $fs.Dispose()
    }

    $size = (Get-Item $outPath).Length
    if ($size -le 0) {
        throw "Output PNG $outPath is empty."
    }
    Write-Host "[PASS] Rendered $fileName (${w}x${h}, $size bytes)"
}

# Render a sample Theme.xaml card
$panel = [System.Windows.Controls.Border]::new()
$panel.Style = $app.Resources['Panel']

$stack = [System.Windows.Controls.StackPanel]::new()
$title = [System.Windows.Controls.TextBlock]::new()
$title.Style = $app.Resources['SectionTitle']
$title.Text = 'KeyGuard Lab Theme Sample'
$stack.Children.Add($title) | Out-Null

$metric = [System.Windows.Controls.TextBlock]::new()
$metric.Style = $app.Resources['Metric']
$metric.Text = '1,234 keys'
$metric.Margin = [System.Windows.Thickness]::new(0, 8, 0, 4)
$stack.Children.Add($metric) | Out-Null

$caption = [System.Windows.Controls.TextBlock]::new()
$caption.Style = $app.Resources['Caption']
$caption.Text = 'Headless render verification'
$stack.Children.Add($caption) | Out-Null

$panel.Child = $stack
Save-VisualPng $panel 360 140 'theme-sample.png'

Write-Host "View render verification completed."
