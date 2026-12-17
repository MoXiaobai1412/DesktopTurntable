param(
    [string]$OutFile = (Join-Path $PSScriptRoot '..\assets\app.ico')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-RoundRectPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = [float]$size / 256.0
    $m = 10.0 * $s
    $rect = New-Object System.Drawing.RectangleF $m, $m, (256.0 * $s - 2 * $m), (256.0 * $s - 2 * $m)
    $path = New-RoundRectPath $rect.X $rect.Y $rect.Width $rect.Height (54.0 * $s)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(255, 35, 72, 132)), ([System.Drawing.Color]::FromArgb(255, 10, 22, 42)), 55.0
    $g.FillPath($brush, $path)

    $cx = 128.0 * $s; $cy = 128.0 * $s
    $ringR = 78.0 * $s
    $ringPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(92, 120, 190, 255)), ([float](9.0 * $s))
    $g.DrawEllipse($ringPen, [float]($cx - $ringR), [float]($cy - $ringR), [float](2 * $ringR), [float](2 * $ringR))

    # inner guide ring
    $innerR = 48.0 * $s
    $innerPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(60, 255, 255, 255)), ([float](4.0 * $s))
    $g.DrawEllipse($innerPen, [float]($cx - $innerR), [float]($cy - $innerR), [float](2 * $innerR), [float](2 * $innerR))

    # orbiting item dots (8 around the wheel)
    $dotR = 16.0 * $s
    $colors = @(
        [System.Drawing.Color]::FromArgb(255, 255, 176, 64),
        [System.Drawing.Color]::FromArgb(255, 238, 247, 255),
        [System.Drawing.Color]::FromArgb(255, 78, 208, 255),
        [System.Drawing.Color]::FromArgb(255, 238, 247, 255),
        [System.Drawing.Color]::FromArgb(255, 78, 208, 255),
        [System.Drawing.Color]::FromArgb(255, 238, 247, 255),
        [System.Drawing.Color]::FromArgb(255, 78, 208, 255),
        [System.Drawing.Color]::FromArgb(255, 238, 247, 255)
    )
    $dotBrushCache = @{}
    for ($i = 0; $i -lt 8; $i++) {
        $a = (-90.0 + 45.0 * $i) * [Math]::PI / 180.0
        $dx = $cx + [Math]::Cos($a) * $ringR
        $dy = $cy + [Math]::Sin($a) * $ringR
        $c = $colors[$i]
        $key = $c.ToArgb()
        if (-not $dotBrushCache.ContainsKey($key)) {
            $dotBrushCache[$key] = New-Object System.Drawing.SolidBrush $c
        }
        if ($i -eq 0) {
            # glow behind the highlighted top item
            $glow = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(70, 255, 176, 64))
            $g.FillEllipse($glow, [float]($dx - $dotR * 1.7), [float]($dy - $dotR * 1.7), [float]($dotR * 3.4), [float]($dotR * 3.4))
            $glow.Dispose()
        }
        $g.FillEllipse($dotBrushCache[$key], [float]($dx - $dotR), [float]($dy - $dotR), [float]($dotR * 2), [float]($dotR * 2))
    }
    foreach ($b in $dotBrushCache.Values) { $b.Dispose() }

    # center disc
    $hubR = 31.0 * $s
    $hubBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 246, 250, 255))
    $g.FillEllipse($hubBrush, [float]($cx - $hubR), [float]($cy - $hubR), [float](2 * $hubR), [float](2 * $hubR))
    # folder glyph inside the hub
    $fw = 34.0 * $s; $fh = 25.0 * $s
    $fx = $cx - $fw / 2.0; $fy = $cy - $fh / 2.0 + 2.0 * $s
    $folderBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 18, 44, 80))
    $tab = New-Object System.Drawing.Drawing2D.GraphicsPath
    $tab.AddRectangle((New-Object System.Drawing.RectangleF $fx, ($fy - 6.0 * $s), ($fw * 0.46), (9.0 * $s)))
    $g.FillPath($folderBrush, $tab)
    $body = New-RoundRectPath $fx $fy $fw $fh (4.0 * $s)
    $g.FillPath($folderBrush, $body)

    $tab.Dispose(); $body.Dispose(); $folderBrush.Dispose(); $hubBrush.Dispose()
    $ringPen.Dispose(); $innerPen.Dispose(); $brush.Dispose(); $path.Dispose()
    $g.Dispose()
    return $bmp
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$frames = @()
foreach ($sz in $sizes) {
    $bmp = New-IconBitmap $sz
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $ms.ToArray()
    $ms.Dispose(); $bmp.Dispose()
    $frames += ,@($sz, $bytes)
}

$outFull = [System.IO.Path]::GetFullPath($OutFile)
$dir = [System.IO.Path]::GetDirectoryName($outFull)
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
$fs = [System.IO.File]::Create($outFull)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([UInt16]0)              # reserved
$bw.Write([UInt16]1)              # type: icon
$bw.Write([UInt16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $sz = [int]$f[0]; $data = [byte[]]$f[1]
    $dimByte = if ($sz -ge 256) { 0 } else { $sz }
    $bw.Write([byte]$dimByte)
    $bw.Write([byte]$dimByte)
    $bw.Write([byte]0)            # palette
    $bw.Write([byte]0)            # reserved
    $bw.Write([UInt16]1)          # planes
    $bw.Write([UInt16]32)         # bit count
    $bw.Write([UInt32]$data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($f in $frames) {
    $data = [byte[]]$f[1]
    $bw.Write($data)
}
$bw.Flush(); $bw.Dispose(); $fs.Dispose()
Write-Output "Wrote $outFull ($((Get-Item $outFull).Length) bytes)"
