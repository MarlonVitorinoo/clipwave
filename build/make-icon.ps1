# Generates build/clipwave.ico from the brand mark: rounded square with a
# violet->magenta gradient and a white wave. System.Drawing only.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$Out = Join-Path $PSScriptRoot 'clipwave.ico'
$Sizes = @(16, 24, 32, 48, 64, 128, 256)

function New-Mark([int]$Size) {
    $bmp = New-Object System.Drawing.Bitmap $Size, $Size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [math]::Max(1, $Size * 0.04)
    $r = $Size * 0.24
    $rect = New-Object System.Drawing.RectangleF $pad, $pad, ($Size - 2 * $pad), ($Size - 2 * $pad)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $path.AddArc(($rect.Right - $d), $rect.Y, $d, $d, 270, 90)
    $path.AddArc(($rect.Right - $d), ($rect.Bottom - $d), $d, $d, 0, 90)
    $path.AddArc($rect.X, ($rect.Bottom - $d), $d, $d, 90, 90)
    $path.CloseFigure()

    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect,
        ([System.Drawing.Color]::FromArgb(255, 124, 58, 237)),
        ([System.Drawing.Color]::FromArgb(255, 236, 72, 153)), 55.0
    $g.FillPath($brush, $path)
    $brush.Dispose()

    # Wave: one sine period across the mark, rounded caps.
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([math]::Max(1.5, $Size * 0.085))
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $pts = New-Object 'System.Collections.Generic.List[System.Drawing.PointF]'
    $x0 = $Size * 0.2
    $x1 = $Size * 0.8
    for ($i = 0; $i -le 32; $i++) {
        $t = $i / 32.0
        $x = $x0 + ($x1 - $x0) * $t
        $y = $Size * 0.5 + [math]::Sin($t * 2 * [math]::PI) * $Size * 0.115
        $pts.Add((New-Object System.Drawing.PointF $x, $y))
    }
    $g.DrawCurve($pen, $pts.ToArray())
    $pen.Dispose()
    $path.Dispose()
    $g.Dispose()
    return $bmp
}

# Render each size; keep PNG bytes (Windows 10+ reads PNG-compressed ICO entries).
$images = @()
foreach ($s in $Sizes) {
    $bmp = New-Mark $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $images += , @{ Size = $s; Bytes = $ms.ToArray() }
    $ms.Dispose()
}

$fs = [System.IO.File]::Create($Out)
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($img in $images) {
    $dim = if ($img.Size -ge 256) { 0 } else { $img.Size }
    $w.Write([byte]$dim); $w.Write([byte]$dim)
    $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$img.Bytes.Length)
    $w.Write([uint32]$offset)
    $offset += $img.Bytes.Length
}
foreach ($img in $images) { $w.Write($img.Bytes) }
$w.Dispose(); $fs.Dispose()

Write-Host "Ícone gerado: $Out ($((Get-Item $Out).Length) bytes)"
