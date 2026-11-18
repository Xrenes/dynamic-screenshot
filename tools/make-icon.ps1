<#
.SYNOPSIS
    Renders the Dynamic Screenshot app icon (rounded gradient tile, white capture corners and an
    "extend" chevron) at every size Windows asks for and packs them into a multi-size .ico file.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
#>
param(
    [string]$OutFile = (Join-Path $PSScriptRoot '..\src\DynamicScreenshot.App\Assets\AppIcon.ico'),
    [string]$PreviewFile = (Join-Path $PSScriptRoot '..\docs\app-icon.png')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)

function New-Point([double]$x, [double]$y) { New-Object System.Drawing.PointF ([single]$x), ([single]$y) }

function New-RoundedPath([double]$x, [double]$y, [double]$w, [double]$h, [double]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [single]($r * 2)
    $path.AddArc([single]$x, [single]$y, $d, $d, 180, 90)
    $path.AddArc([single]($x + $w - $d), [single]$y, $d, $d, 270, 90)
    $path.AddArc([single]($x + $w - $d), [single]($y + $h - $d), $d, $d, 0, 90)
    $path.AddArc([single]$x, [single]($y + $h - $d), $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-IconBitmap([int]$size) {
    $bitmap = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = [double]$size
    $inset = [Math]::Max(0.5, $s * 0.035)
    $tile = New-RoundedPath $inset $inset ($s - 2 * $inset) ($s - 2 * $inset) ($s * 0.23)
    $gradient = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Point 0 0), (New-Point $s $s),
        ([System.Drawing.Color]::FromArgb(255, 74, 132, 255)), ([System.Drawing.Color]::FromArgb(255, 132, 88, 255))
    $g.FillPath($gradient, $tile)

    # Soft highlight across the top half for depth (skipped at tiny sizes).
    if ($size -ge 32) {
        # Span the full tile: GDI+ tiles gradients beyond their end point, which would leave a seam.
        $shine = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Point 0 (-1)), (New-Point 0 ($s + 1)),
            ([System.Drawing.Color]::FromArgb(50, 255, 255, 255)), ([System.Drawing.Color]::FromArgb(0, 255, 255, 255))
        $g.FillPath($shine, $tile)
        $shine.Dispose()
    }

    $stroke = [Math]::Max(1.6, $s * 0.078)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([single]$stroke)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round

    # Capture corners around an inner frame.
    $l = $s * 0.25; $t = $s * 0.21; $r = $s * 0.75; $b = $s * 0.59; $c = $s * 0.14
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((New-Point $l ($t + $c)), (New-Point $l $t), (New-Point ($l + $c) $t)))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((New-Point ($r - $c) $t), (New-Point $r $t), (New-Point $r ($t + $c))))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((New-Point $r ($b - $c)), (New-Point $r $b), (New-Point ($r - $c) $b)))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((New-Point ($l + $c) $b), (New-Point $l $b), (New-Point $l ($b - $c))))

    # "Keeps going" chevron below the frame.
    $chevron = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(235, 255, 255, 255)), ([single]$stroke)
    $chevron.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $chevron.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $chevron.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $g.DrawLines($chevron, [System.Drawing.PointF[]]@((New-Point ($s * 0.37) ($s * 0.69)), (New-Point ($s * 0.5) ($s * 0.80)), (New-Point ($s * 0.63) ($s * 0.69))))

    $pen.Dispose(); $chevron.Dispose(); $gradient.Dispose(); $tile.Dispose(); $g.Dispose()
    return $bitmap
}

# Classic 32-bit DIB icon entry (BITMAPINFOHEADER + bottom-up BGRA + empty AND mask).
function Get-DibBytes([System.Drawing.Bitmap]$bitmap) {
    $size = $bitmap.Width
    $rect = New-Object System.Drawing.Rectangle 0, 0, $size, $size
    $data = $bitmap.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $raw = New-Object byte[] ($data.Stride * $size)
    [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $raw, 0, $raw.Length)
    $bitmap.UnlockBits($data)

    $maskRow = [int]([Math]::Ceiling($size / 32.0) * 4)
    $stream = New-Object System.IO.MemoryStream
    $writer = New-Object System.IO.BinaryWriter($stream)
    $writer.Write([UInt32]40); $writer.Write([Int32]$size); $writer.Write([Int32]($size * 2))
    $writer.Write([UInt16]1); $writer.Write([UInt16]32); $writer.Write([UInt32]0)
    $writer.Write([UInt32]($size * $size * 4 + $maskRow * $size))
    $writer.Write([Int32]0); $writer.Write([Int32]0); $writer.Write([UInt32]0); $writer.Write([UInt32]0)
    for ($y = $size - 1; $y -ge 0; $y--) { $writer.Write($raw, $y * $data.Stride, $size * 4) }
    $writer.Write((New-Object byte[] ($maskRow * $size)))
    $writer.Flush()
    return , $stream.ToArray()
}

function Get-PngBytes([System.Drawing.Bitmap]$bitmap) {
    $stream = New-Object System.IO.MemoryStream
    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    return , $stream.ToArray()
}

$entries = @()
foreach ($size in $sizes) {
    $bitmap = New-IconBitmap $size
    if ($size -ge 128) { $bytes = Get-PngBytes $bitmap } else { $bytes = Get-DibBytes $bitmap }
    if ($size -eq 256 -and $PreviewFile) {
        New-Item -ItemType Directory -Force -Path (Split-Path $PreviewFile) | Out-Null
        $bitmap.Save($PreviewFile, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    $bitmap.Dispose()
    $entries += , @{ Size = $size; Bytes = $bytes }
}

$output = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter($output)
$writer.Write([UInt16]0); $writer.Write([UInt16]1); $writer.Write([UInt16]$entries.Count)
$offset = 6 + 16 * $entries.Count
foreach ($entry in $entries) {
    $dimension = if ($entry.Size -ge 256) { 0 } else { $entry.Size }
    $writer.Write([byte]$dimension); $writer.Write([byte]$dimension); $writer.Write([byte]0); $writer.Write([byte]0)
    $writer.Write([UInt16]1); $writer.Write([UInt16]32)
    $writer.Write([UInt32]$entry.Bytes.Length); $writer.Write([UInt32]$offset)
    $offset += $entry.Bytes.Length
}
foreach ($entry in $entries) { $writer.Write([byte[]]$entry.Bytes) }
$writer.Flush()

New-Item -ItemType Directory -Force -Path (Split-Path $OutFile) | Out-Null
[System.IO.File]::WriteAllBytes((Resolve-Path (Split-Path $OutFile)).Path + '\' + (Split-Path $OutFile -Leaf), $output.ToArray())
Write-Output "Wrote $($entries.Count) sizes to $OutFile"
