# Builds MicPulse.exe and an unsigned MSIX for Partner Center.
# For a Store upload pass the three values from Partner Center > Product identity.
param([string]$Name, [string]$Publisher, [string]$PublisherName)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot; $out = "$root\build"; $layout = "$out\layout"
New-Item -ItemType Directory -Force "$layout\Assets" | Out-Null

Add-Type -AssemblyName System.Drawing
function New-Logo($size, $path) {
    $b = [System.Drawing.Bitmap]::new([int]$size, [int]$size)
    $g = [System.Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.ScaleTransform($size / 100, $size / 100)
    $g.FillEllipse([System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(37, 99, 235)), 2, 2, 96, 96)
    $w = [System.Drawing.Brushes]::White; $p = [System.Drawing.Pen]::new([System.Drawing.Color]::White, 6)
    $g.FillEllipse($w, 37, 18, 26, 26); $g.FillRectangle($w, 37, 31, 26, 18); $g.FillEllipse($w, 37, 36, 26, 26)
    $g.DrawArc($p, 27, 27, 46, 46, 0, 180); $g.DrawLine($p, 50, 73, 50, 84); $g.DrawLine($p, 37, 84, 63, 84)
    $g.Dispose(); $b.Save($path, [System.Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
}
New-Logo 50 "$layout\Assets\StoreLogo.png"
New-Logo 44 "$layout\Assets\Square44.png"
New-Logo 150 "$layout\Assets\Square150.png"

# .ico wrapping a 256px PNG
New-Logo 256 "$out\icon.png"
$png = [IO.File]::ReadAllBytes("$out\icon.png")
$ico = [byte[]](0,0,1,0,1,0, 0,0,0,0,1,0,32,0) + [BitConverter]::GetBytes([int]$png.Length) + [BitConverter]::GetBytes([int]22) + $png
[IO.File]::WriteAllBytes("$out\icon.ico", [byte[]]$ico)

$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$fw\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$layout\MicPulse.exe" "/win32icon:$out\icon.ico" `
    "/resource:$root\src\MainWindow.xaml,MainWindow.xaml" "/resource:$root\src\Widget.xaml,Widget.xaml" "/lib:$fw\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll `
    /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "$root\src\App.cs" "$root\src\Device.cs" "$root\src\Meter.cs" "$root\src\Widget.cs" "$root\src\Alert.cs" "$root\src\Estimate.cs" "$root\src\Settings.cs" "$root\src\History.cs" "$root\src\Gauge.cs" "$root\src\AudioWatch.cs" "$root\src\Theme.cs"
if ($LASTEXITCODE) { throw 'compile failed' }

# Installer (one exe: setup and uninstaller) and portable zip for GitHub releases.
$version = [regex]::Match((Get-Content "$root\src\App.cs" -Raw), 'AssemblyVersion\("(\d+\.\d+\.\d+)').Groups[1].Value
$setup = "$out\MicPulse-Setup-$version.exe"
& "$fw\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ "/out:$setup" "/win32icon:$out\icon.ico" `
    "/resource:$layout\MicPulse.exe,MicPulse.exe" /r:System.Windows.Forms.dll "$root\installer\Setup.cs"
if ($LASTEXITCODE) { throw 'installer compile failed' }
$zip = "$out\MicPulse-$version-portable.zip"
Remove-Item $zip -ErrorAction SilentlyContinue
Compress-Archive "$layout\MicPulse.exe" $zip
Get-FileHash $setup, $zip -Algorithm SHA256 | ForEach-Object { "$($_.Hash.ToLower())  $(Split-Path $_.Path -Leaf)" } | Set-Content "$out\SHA256SUMS.txt"

[xml]$manifest = Get-Content "$root\package\AppxManifest.xml" -Raw -Encoding UTF8
if ($Name) { $manifest.Package.Identity.Name = $Name }
if ($Publisher) { $manifest.Package.Identity.Publisher = $Publisher }
if ($PublisherName) { $manifest.Package.Properties.PublisherDisplayName = $PublisherName }
$manifest.Save("$layout\AppxManifest.xml")
$makeappx = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\makeappx.exe" | Select-Object -Last 1
if ($makeappx) {
    & $makeappx.FullName pack /o /d $layout /p "$out\MicPulse.msix" | Select-Object -Last 3
    if ($LASTEXITCODE) { throw 'packaging failed' }
}
