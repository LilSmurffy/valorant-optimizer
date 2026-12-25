<#
.SYNOPSIS
  Draws the WinPulse icon and writes assets\WinPulse.ico, the PNG sizes and the SVG from one set of points.
.DESCRIPTION
  Original artwork: a pulse line on a rounded graphite tile. Run it again only to change the design.
#>
param([string]$OutputFolder = (Join-Path (Split-Path $PSScriptRoot) 'assets'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$top, $bottom, $line, $dot = '#2B3137', '#14171A', '#2DD4BF', '#A7F3E4'
# The line on a 64-unit grid: flat, dip, peak, dip, flat
$points = @(@(10, 34), @(20, 34), @(25, 42), @(33, 16), @(40, 48), @(45, 34), @(50, 34))

function New-Tile([int]$Size) {
    $bitmap = [Drawing.Bitmap]::new($Size, $Size, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $k = $Size / 64.0
    $box = [Drawing.RectangleF]::new(2 * $k, 2 * $k, 60 * $k, 60 * $k); $d = 28 * $k
    $path = [Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc($box.X, $box.Y, $d, $d, 180, 90); $path.AddArc($box.Right - $d, $box.Y, $d, $d, 270, 90)
    $path.AddArc($box.Right - $d, $box.Bottom - $d, $d, $d, 0, 90); $path.AddArc($box.X, $box.Bottom - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $fill = [Drawing.Drawing2D.LinearGradientBrush]::new($box, [Drawing.ColorTranslator]::FromHtml($top), [Drawing.ColorTranslator]::FromHtml($bottom), 90)
    $g.FillPath($fill, $path)
    # Small sizes need a heavier line to stay readable
    $width = if ($Size -le 24) { 7 } elseif ($Size -le 48) { 6 } else { 5 }
    $pen = [Drawing.Pen]::new([Drawing.ColorTranslator]::FromHtml($line), $width * $k)
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
    $g.DrawLines($pen, [Drawing.PointF[]]($points | ForEach-Object { [Drawing.PointF]::new($_[0] * $k, $_[1] * $k) }))
    if ($Size -ge 48) {
        $r = 3.6 * $k; $end = $points[-1]
        $g.FillEllipse([Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($dot)), $end[0] * $k - $r, $end[1] * $k - $r, 2 * $r, 2 * $r)
    }
    $g.Dispose()
    $stream = [IO.MemoryStream]::new(); $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png); $bitmap.Dispose()
    , $stream.ToArray()
}

New-Item -ItemType Directory -Force $OutputFolder | Out-Null
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = $sizes | ForEach-Object { , (New-Tile $_) }
$out = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $OutputFolder 'WinPulse.ico')))
$out.Write([uint16]0); $out.Write([uint16]1); $out.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $edge = [byte]($sizes[$i] % 256)
    $out.Write($edge); $out.Write($edge); $out.Write([byte]0); $out.Write([byte]0); $out.Write([uint16]1); $out.Write([uint16]32)
    $out.Write([uint32]$images[$i].Length); $out.Write([uint32]$offset); $offset += $images[$i].Length
}
foreach ($image in $images) { $out.Write([byte[]]$image) }
$out.Dispose()
[IO.File]::WriteAllBytes((Join-Path $OutputFolder 'WinPulse-256.png'), $images[-1])

$text = ($points | ForEach-Object { "$($_[0]),$($_[1])" }) -join ' '
@"
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" role="img" aria-label="WinPulse">
  <defs><linearGradient id="g" x1="0" y1="0" x2="0" y2="1"><stop stop-color="$top"/><stop offset="1" stop-color="$bottom"/></linearGradient></defs>
  <rect x="2" y="2" width="60" height="60" rx="14" fill="url(#g)"/>
  <polyline points="$text" fill="none" stroke="$line" stroke-width="5" stroke-linecap="round" stroke-linejoin="round"/>
  <circle cx="$($points[-1][0])" cy="$($points[-1][1])" r="3.6" fill="$dot"/>
</svg>
"@ | Set-Content -LiteralPath (Join-Path $OutputFolder 'WinPulse.svg') -Encoding utf8
