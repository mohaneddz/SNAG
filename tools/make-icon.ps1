<#
.SYNOPSIS
    Generates assets\app.ico from assets\snag-primary.png and assets\snag-accent.png (multi-size PNG-compressed ICO).
#>
param([string]$Out = (Join-Path $PSScriptRoot '..\assets\app.ico'))

Add-Type -AssemblyName System.Drawing
$assetsDir = Join-Path $PSScriptRoot '..\assets'
$primPath = Join-Path $assetsDir 'snag-primary.png'
$accPath = Join-Path $assetsDir 'snag-accent.png'
$primImg = [System.Drawing.Image]::FromFile($primPath)
$accImg = [System.Drawing.Image]::FromFile($accPath)

function Draw-Tinted($g, $img, $dst, $r, $gr, $b) {
    $ia = New-Object System.Drawing.Imaging.ImageAttributes
    $cm = New-Object System.Drawing.Imaging.ColorMatrix
    $cm.Matrix00 = $r / 255.0
    $cm.Matrix11 = $gr / 255.0
    $cm.Matrix22 = $b / 255.0
    $cm.Matrix33 = 1.0
    $ia.SetColorMatrix($cm)
    $g.DrawImage($img, $dst, 0, 0, $img.Width, $img.Height, [System.Drawing.GraphicsUnit]::Pixel, $ia)
    $ia.Dispose()
}

function Render-PngBytes([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $rad = [Math]::Max(2, [int]($size * 0.22))
    $tile = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $rad * 2
    $tile.AddArc(0, 0, $d, $d, 180, 90)
    $tile.AddArc($size - $d, 0, $d, $d, 270, 90)
    $tile.AddArc($size - $d, $size - $d, $d, $d, 0, 90)
    $tile.AddArc(0, $size - $d, $d, $d, 90, 90)
    $tile.CloseFigure()
    $bg = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 18, 18, 22))
    $g.FillPath($bg, $tile)
    $bg.Dispose()
    $tile.Dispose()

    $pad = [int][Math]::Max(2, [int][Math]::Round($size * 0.11))
    $dw = [int]($size - ($pad * 2))
    $dst = New-Object System.Drawing.Rectangle($pad, $pad, $dw, $dw)
    Draw-Tinted $g $primImg $dst 255 255 255
    Draw-Tinted $g $accImg $dst 147 51 234

    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return $ms.ToArray()
}

$sizes = @(16, 24, 32, 48, 64, 256)
$frames = New-Object System.Collections.ArrayList
foreach ($sz in $sizes) { [void]$frames.Add(@{ Size = $sz; Bytes = (Render-PngBytes $sz) }) }

$primImg.Dispose()
$accImg.Dispose()

$fs = [System.IO.File]::Create($Out)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$frames.Count)

$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $sz = [int]$f.Size
    [byte[]]$bytes = $f.Bytes
    $bw.Write([byte]($(if ($sz -eq 256) { 0 } else { $sz })))
    $bw.Write([byte]($(if ($sz -eq 256) { 0 } else { $sz })))
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$bytes.Length)
    $bw.Write([uint32]$offset)
    $offset += $bytes.Length
}
foreach ($f in $frames) { [byte[]]$b = $f.Bytes; $bw.Write($b) }
$bw.Close()
$fs.Close()
Write-Host "Generated $Out" -ForegroundColor Green
