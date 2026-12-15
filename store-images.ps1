# Composes 1366x768 Store screenshots from the captures in docs/.
Add-Type -AssemblyName System.Drawing
$docs = "$PSScriptRoot\docs"
foreach ($lang in '', '-ar') {
    $canvas = [System.Drawing.Bitmap]::new(1366, 768)
    $g = [System.Drawing.Graphics]::FromImage($canvas); $g.InterpolationMode = 'HighQualityBicubic'
    $g.Clear([System.Drawing.Color]::FromArgb(24, 32, 56))
    $main = [System.Drawing.Image]::FromFile("$docs\main$lang.png"); $widget = [System.Drawing.Image]::FromFile("$docs\main-widget$lang.png")
    # The window is tall; the Store image shows its top part (gauges and main controls).
    $cropH = [Math]::Min(800, $main.Height)
    $top = $main.Clone([System.Drawing.Rectangle]::new(0, 0, $main.Width, $cropH), $main.PixelFormat)
    $h = 700; $w = [int]($main.Width * $h / $cropH)
    $g.DrawImage($top, 230, 34, $w, $h)
    $g.DrawImage($widget, 850, 250, [int]($widget.Width * 1.4), [int]($widget.Height * 1.4))
    $g.Dispose(); $canvas.Save("$docs\store$lang.png", [System.Drawing.Imaging.ImageFormat]::Png)
    $canvas.Dispose(); $main.Dispose(); $widget.Dispose()
}
