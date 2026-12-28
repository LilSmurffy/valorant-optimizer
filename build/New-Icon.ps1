<#
.SYNOPSIS
  Draws the RemedyOs logo and writes assets\RemedyOs.ico, the large PNG and the SVG from one set of shapes.
.DESCRIPTION
  Original artwork: two blades that lean together to a peak, and a light in the archway between them. The moving logo in the
  app (src\RemedyOs.UI\Controls\LogoMark.xaml) uses the same shapes, and a unit test compares them. Run this again only to
  change the design.
#>
param([string]$OutputFolder = (Join-Path (Split-Path $PSScriptRoot) 'assets'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

# On a grid of 64 units, y points down
$left = 'M31,10.5 C28.3,21.5 21,38 10.8,52.2 C16.2,48.9 20.6,47 24.6,46 C24.6,38.6 27.2,34 31,33 Z'
$right = 'M33,10.5 C35.7,21.5 43,38 53.2,52.2 C47.8,48.9 43.4,47 39.4,46 C39.4,38.6 36.8,34 33,33 Z'
$light = 32, 43.4, 3.4
# The same picture for 24 pixels and less, with a wider gap and a larger light, or both would be a blur
$smallLeft = 'M30,8 C27.4,20 19.4,38.6 7.6,54.4 C13.4,50.8 18,48.6 22,47.6 C22,39.4 25,34.6 30,33 Z'
$smallRight = 'M34,8 C36.6,20 44.6,38.6 56.4,54.4 C50.6,50.8 46,48.6 42,47.6 C42,39.4 39,34.6 34,33 Z'
$smallLight = 32, 44.4, 5
$tileColors, $leftColors, $rightColors, $lightColors = ('#2A2D38', '#121319'), ('#A9B1FF', '#6470F0'), ('#7F8BFF', '#4650C8'), ('#5FE3D0', '#38CDBB')

function Get-Fill([string[]]$Colors) {
    [Windows.Media.LinearGradientBrush]::new([Windows.Media.ColorConverter]::ConvertFromString($Colors[0]), [Windows.Media.ColorConverter]::ConvertFromString($Colors[1]), [Windows.Point]::new(0, 0), [Windows.Point]::new(0, 1))
}

function New-Tile([int]$Size) {
    $l, $r, $c = if ($Size -le 24) { $smallLeft, $smallRight, $smallLight } else { $left, $right, $light }
    $edge = if ($Size -le 24) { 0 } else { 2 }
    $visual = [Windows.Media.DrawingVisual]::new(); $pen = $visual.RenderOpen()
    $pen.PushTransform([Windows.Media.ScaleTransform]::new($Size / 64, $Size / 64))
    $pen.DrawRoundedRectangle((Get-Fill $tileColors), $null, [Windows.Rect]::new($edge, $edge, 64 - 2 * $edge, 64 - 2 * $edge), 14, 14)
    $pen.DrawGeometry((Get-Fill $leftColors), $null, [Windows.Media.Geometry]::Parse($l))
    $pen.DrawGeometry((Get-Fill $rightColors), $null, [Windows.Media.Geometry]::Parse($r))
    $pen.DrawEllipse((Get-Fill $lightColors), $null, [Windows.Point]::new($c[0], $c[1]), $c[2], $c[2])
    $pen.Close()
    $picture = [Windows.Media.Imaging.RenderTargetBitmap]::new($Size, $Size, 96, 96, [Windows.Media.PixelFormats]::Pbgra32); $picture.Render($visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new(); $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($picture))
    $stream = [IO.MemoryStream]::new(); $encoder.Save($stream)
    , $stream.ToArray()
}

New-Item -ItemType Directory -Force $OutputFolder | Out-Null
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = $sizes | ForEach-Object { , (New-Tile $_) }
$out = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $OutputFolder 'RemedyOs.ico')))
$out.Write([uint16]0); $out.Write([uint16]1); $out.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $edge = [byte]($sizes[$i] % 256)
    $out.Write($edge); $out.Write($edge); $out.Write([byte]0); $out.Write([byte]0); $out.Write([uint16]1); $out.Write([uint16]32)
    $out.Write([uint32]$images[$i].Length); $out.Write([uint32]$offset); $offset += $images[$i].Length
}
foreach ($image in $images) { $out.Write([byte[]]$image) }
$out.Dispose()
[IO.File]::WriteAllBytes((Join-Path $OutputFolder 'RemedyOs-256.png'), $images[-1])

function Get-Gradient([string]$Id, [string[]]$Colors) { "<linearGradient id=`"$Id`" x1=`"0`" y1=`"0`" x2=`"0`" y2=`"1`"><stop stop-color=`"$($Colors[0])`"/><stop offset=`"1`" stop-color=`"$($Colors[1])`"/></linearGradient>" }
$svg = @"
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" role="img" aria-label="RemedyOS">
  <defs>
    $(Get-Gradient 'tile' $tileColors)
    $(Get-Gradient 'left' $leftColors)
    $(Get-Gradient 'right' $rightColors)
    $(Get-Gradient 'light' $lightColors)
  </defs>
  <rect x="2" y="2" width="60" height="60" rx="14" fill="url(#tile)"/>
  <path d="$left" fill="url(#left)"/>
  <path d="$right" fill="url(#right)"/>
  <circle cx="$($light[0])" cy="$($light[1])" r="$($light[2])" fill="url(#light)"/>
</svg>
"@
[IO.File]::WriteAllText((Join-Path $OutputFolder 'RemedyOs.svg'), $svg.Replace("`r`n", "`n") + "`n")
