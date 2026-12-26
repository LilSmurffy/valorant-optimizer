<#
.SYNOPSIS
  Draws the two pictures of the installer from the RemedyOs icon.
#>
param([Parameter(Mandatory)][string]$OutputFolder)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $OutputFolder | Out-Null
$icon = [Drawing.Image]::FromFile((Resolve-Path (Join-Path $PSScriptRoot '..\..\assets\RemedyOs-256.png')).Path)

function New-Picture([string]$Name, [int]$Width, [int]$Height, [scriptblock]$Draw) {
    $picture = [Drawing.Bitmap]::new($Width, $Height, [Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $g = [Drawing.Graphics]::FromImage($picture)
    $g.InterpolationMode = 'HighQualityBicubic'; $g.Clear([Drawing.Color]::White)
    & $Draw $g
    $picture.Save((Join-Path $OutputFolder $Name), [Drawing.Imaging.ImageFormat]::Bmp)
    $g.Dispose(); $picture.Dispose()
}
# Windows Installer fixes these sizes, and writes black text on the white part
New-Picture 'banner.bmp' 493 58 { param($g) $g.DrawImage($icon, 440, 8, 42, 42) }
New-Picture 'dialog.bmp' 493 312 {
    param($g)
    $side = [Drawing.Rectangle]::new(0, 0, 164, 312)
    $g.FillRectangle([Drawing.Drawing2D.LinearGradientBrush]::new($side, [Drawing.ColorTranslator]::FromHtml('#2B3137'), [Drawing.ColorTranslator]::FromHtml('#14171A'), 90), $side)
    $g.DrawImage($icon, 34, 108, 96, 96)
}
$icon.Dispose()
