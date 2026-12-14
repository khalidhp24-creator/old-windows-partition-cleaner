# Generates a crisp multi-resolution Windows .ico (16x16, 32x32, 48x48 ARGB DIB + 256x256 PNG)
# representing Old Windows Partition Cleaner: slate-navy rounded tile, silver drive, emerald shield, gold sparkle.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-RoundedRectPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $gp = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $gp.AddArc($x, $y, $d, $d, 180, 90)
    $gp.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $gp.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $gp.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $gp.CloseFigure()
    return $gp
}

function Render-AppBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = [float]$size
    $u = $s / 256.0

    # 1. Deep slate-navy rounded square tile with cyan-blue border
    $pad = 12 * $u
    $tileW = $s - 2 * $pad
    $tilePath = New-RoundedRectPath $pad $pad $tileW $tileW (44 * $u)
    $bgRect = New-Object System.Drawing.RectangleF($pad, $pad, $tileW, $tileW)
    $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $bgRect,
        [System.Drawing.Color]::FromArgb(255, 15, 23, 42),
        [System.Drawing.Color]::FromArgb(255, 30, 58, 95),
        45.0
    )
    $g.FillPath($bgBrush, $tilePath)
    $borderPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(215, 56, 189, 248), [float][Math]::Max(1.0, 5.0 * $u))
    $g.DrawPath($borderPen, $tilePath)
    $borderPen.Dispose(); $bgBrush.Dispose(); $tilePath.Dispose()

    # 2. Silver-white drive body in upper-left/center
    $dx = 38 * $u; $dy = 58 * $u; $dw = 148 * $u; $dh = 104 * $u
    $drvPath = New-RoundedRectPath $dx $dy $dw $dh (16 * $u)
    $drvRect = New-Object System.Drawing.RectangleF($dx, $dy, $dw, $dh)
    $drvBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $drvRect,
        [System.Drawing.Color]::FromArgb(255, 241, 245, 249),
        [System.Drawing.Color]::FromArgb(255, 148, 163, 184),
        90.0
    )
    $g.FillPath($drvBrush, $drvPath)
    $drvPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 71, 85, 105), [float][Math]::Max(1.0, 3.0 * $u))
    $g.DrawPath($drvPen, $drvPath)
    $drvPen.Dispose(); $drvBrush.Dispose(); $drvPath.Dispose()

    # Drive front slot & cyan activity LED
    $slotPath = New-RoundedRectPath (52 * $u) (124 * $u) (116 * $u) (22 * $u) (7 * $u)
    $slotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 30, 41, 59))
    $g.FillPath($slotBrush, $slotPath)
    $slotBrush.Dispose(); $slotPath.Dispose()

    $ledBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 56, 189, 248))
    $g.FillEllipse($ledBrush, 60 * $u, 130 * $u, 11 * $u, 11 * $u)
    $ledBrush.Dispose()

    # 3. Gold/amber cleanup sparkle accent (top-right)
    $cx = 198 * $u; $cy = 56 * $u; $ro = 26 * $u; $ri = 8 * $u
    $starPts = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF($cx, ($cy - $ro))),
        (New-Object System.Drawing.PointF(($cx + $ri), ($cy - $ri))),
        (New-Object System.Drawing.PointF(($cx + $ro), $cy)),
        (New-Object System.Drawing.PointF(($cx + $ri), ($cy + $ri))),
        (New-Object System.Drawing.PointF($cx, ($cy + $ro))),
        (New-Object System.Drawing.PointF(($cx - $ri), ($cy + $ri))),
        (New-Object System.Drawing.PointF(($cx - $ro), $cy)),
        (New-Object System.Drawing.PointF(($cx - $ri), ($cy - $ri)))
    )
    $starBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 251, 191, 36))
    $g.FillPolygon($starBrush, $starPts)
    $starBrush.Dispose()

    # 4. Emerald-green protective shield overlay (lower-right)
    $shPts = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF((182 * $u), (108 * $u))),
        (New-Object System.Drawing.PointF((230 * $u), (124 * $u))),
        (New-Object System.Drawing.PointF((226 * $u), (176 * $u))),
        (New-Object System.Drawing.PointF((182 * $u), (226 * $u))),
        (New-Object System.Drawing.PointF((138 * $u), (176 * $u))),
        (New-Object System.Drawing.PointF((134 * $u), (124 * $u)))
    )
    $shPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $shPath.AddPolygon($shPts)
    $shRect = New-Object System.Drawing.RectangleF((134 * $u), (108 * $u), (96 * $u), (118 * $u))
    $shBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $shRect,
        [System.Drawing.Color]::FromArgb(255, 16, 185, 129),
        [System.Drawing.Color]::FromArgb(255, 5, 150, 105),
        90.0
    )
    $g.FillPath($shBrush, $shPath)
    $shPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 236, 253, 245), [float][Math]::Max(1.2, 4.5 * $u))
    $shPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $g.DrawPath($shPen, $shPath)
    $shPen.Dispose(); $shBrush.Dispose(); $shPath.Dispose()

    # Crisp white checkmark inside shield
    $chkPen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, [float][Math]::Max(1.6, 11.0 * $u))
    $chkPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $chkPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $chkPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $chkPts = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF((160 * $u), (166 * $u))),
        (New-Object System.Drawing.PointF((177 * $u), (184 * $u))),
        (New-Object System.Drawing.PointF((207 * $u), (146 * $u)))
    )
    $g.DrawLines($chkPen, $chkPts)
    $chkPen.Dispose()

    $g.Dispose()
    return $bmp
}

function Convert-BitmapToDib([System.Drawing.Bitmap]$bmp) {
    $w = $bmp.Width; $h = $bmp.Height
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    # BITMAPINFOHEADER (40 bytes) — height is 2*h for XOR + AND mask
    $bw.Write([int]40)
    $bw.Write([int]$w)
    $bw.Write([int]($h * 2))
    $bw.Write([int16]1)
    $bw.Write([int16]32)
    $bw.Write([int]0)
    $bw.Write([int]($w * $h * 4))
    $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0)

    # Bottom-up BGRA pixels
    for ($y = $h - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $w; $x++) {
            $c = $bmp.GetPixel($x, $y)
            $bw.Write([byte]$c.B); $bw.Write([byte]$c.G); $bw.Write([byte]$c.R); $bw.Write([byte]$c.A)
        }
    }
    # 1-bpp AND mask padded to 4-byte rows (all 0 since alpha channel carries transparency)
    $andStride = [int]([Math]::Ceiling($w / 32.0) * 4)
    $bw.Write((New-Object byte[] ($andStride * $h)))
    $bw.Flush()
    return $ms.ToArray()
}

function Convert-BitmapToPng([System.Drawing.Bitmap]$bmp) {
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    return $ms.ToArray()
}

$rootDir = Split-Path $PSScriptRoot -Parent
$outIco = Join-Path $rootDir 'src\app.ico'
$pubDir = Join-Path $rootDir 'publishing'
New-Item -ItemType Directory -Force $pubDir | Out-Null
$sizes = @(16, 32, 48, 256)
$payloads = @()
foreach ($sz in $sizes) {
    $bmp = Render-AppBitmap $sz
    try {
        if ($sz -eq 256) {
            $bytes = Convert-BitmapToPng $bmp
            [System.IO.File]::WriteAllBytes((Join-Path $pubDir 'icon-256.png'), $bytes)
        }
        else { $bytes = Convert-BitmapToDib $bmp }
        $payloads += ,@($sz, $bytes)
    } finally {
        $bmp.Dispose()
    }
}
$bmp128 = Render-AppBitmap 128
try {
    [System.IO.File]::WriteAllBytes((Join-Path $pubDir 'icon-128.png'), (Convert-BitmapToPng $bmp128))
} finally {
    $bmp128.Dispose()
}

$fs = [System.IO.File]::Create($outIco)
$w = New-Object System.IO.BinaryWriter($fs)
try {
    # ICONDIR
    $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$payloads.Count)
    $offset = 6 + 16 * $payloads.Count
    foreach ($p in $payloads) {
        $sz = [int]$p[0]; $bytes = [byte[]]$p[1]
        $dim = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
        $w.Write($dim); $w.Write($dim); $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([int16]1); $w.Write([int16]32)
        $w.Write([int]$bytes.Length); $w.Write([int]$offset)
        $offset += $bytes.Length
    }
    foreach ($p in $payloads) { $w.Write([byte[]]$p[1]) }
} finally {
    $w.Dispose(); $fs.Dispose()
}

$icoTest = New-Object System.Drawing.Icon($outIco)
$icoTest.Dispose()
Get-Item $outIco | Select-Object FullName, Length, LastWriteTime
