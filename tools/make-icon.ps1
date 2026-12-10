<#
.SYNOPSIS
    Generates assets\app.ico from the SNAG vector logo (multi-size PNG-compressed ICO).
#>
param([string]$Out = (Join-Path $PSScriptRoot '..\assets\app.ico'))

Add-Type -AssemblyName System.Drawing

function Draw-SnagHalf($g, $color) {
    $b = New-Object System.Drawing.SolidBrush($color)
    $hook = New-Object System.Drawing.Drawing2D.GraphicsPath
    $hook.AddLine(122, -122, -10, -122)
    $hook.AddBezier(-10, -122, -90, -122, -128, -80, -128, -30)
    $hook.AddBezier(-128, -30, -128, 12, -98, 38, -50, 40)
    $hook.AddBezier(-50, 40, -62, 20, -64, -4, -56, -24)
    $hook.AddBezier(-56, -24, -47, -46, -26, -58, 4, -58)
    $hook.AddLine(4, -58, 92, -58)
    $hook.CloseFigure()
    $g.FillPath($b, $hook)
    $hook.Dispose()

    $clasp = New-Object System.Drawing.Drawing2D.GraphicsPath
    $clasp.AddBezier(-12, -42, -4, -50, 10, -50, 18, -42)
    $clasp.AddLine(18, -42, 28, -32)
    $clasp.AddLine(28, -32, -2, -2)
    $clasp.AddBezier(-2, -2, -8, 4, -8, 14, -2, 20)
    $clasp.AddLine(-2, 20, -12, 30)
    $clasp.AddLine(-12, 30, -34, 8)
    $clasp.AddBezier(-34, 8, -42, 0, -42, -12, -34, -20)
    $clasp.CloseFigure()
    $g.FillPath($b, $clasp)
    $clasp.Dispose()

    $d1 = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d1.AddLine(-48, 42, -80, 52)
    $d1.AddBezier(-80, 52, -88, 54, -90, 64, -82, 67)
    $d1.AddBezier(-82, 67, -77, 69, -72, 67, -66, 62)
    $d1.AddLine(-66, 62, -42, 46)
    $d1.CloseFigure()
    $g.FillPath($b, $d1)
    $d1.Dispose()

    $d2 = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d2.AddLine(-34, 56, -52, 78)
    $d2.AddBezier(-52, 78, -57, 84, -50, 93, -42, 89)
    $d2.AddBezier(-42, 89, -37, 86, -34, 80, -30, 72)
    $d2.AddLine(-30, 72, -28, 59)
    $d2.CloseFigure()
    $g.FillPath($b, $d2)
    $d2.Dispose()
    $b.Dispose()
}

function Render-PngBytes([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    # Dark rounded tile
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

    $pad = $size * 0.13
    $scale = ($size - $pad * 2) / 310.0
    $g.TranslateTransform($size / 2.0, $size / 2.0)
    $g.ScaleTransform($scale, $scale)
    Draw-SnagHalf $g ([System.Drawing.Color]::White)
    $g.RotateTransform(180)
    Draw-SnagHalf $g ([System.Drawing.Color]::FromArgb(255, 147, 51, 234))

    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return $ms.ToArray()
}

$sizes = @(16, 24, 32, 48, 64, 256)
$frames = New-Object System.Collections.ArrayList
foreach ($sz in $sizes) { [void]$frames.Add(@{ Size = $sz; Bytes = (Render-PngBytes $sz) }) }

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
