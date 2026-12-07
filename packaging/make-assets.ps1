# Generates all MSIX/Store logo assets and AppIcon.ico featuring a distinctive camera-sun + bold "AUTO" badge.
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$assets = Join-Path $root "Assets"
$listing = Join-Path $root "StoreListing"
New-Item -ItemType Directory -Force -Path $assets, $listing | Out-Null

function New-RoundedPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [Math]::Min([Math]::Min($w, $h), $r * 2)
    if ($d -le 1) {
        $p.AddRectangle((New-Object System.Drawing.RectangleF $x, $y, $w, $h))
        return $p
    }
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-IconBitmap([int]$w, [int]$h, [bool]$rounded) {
    $bmp = New-Object System.Drawing.Bitmap $w, $h, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear([System.Drawing.Color]::Transparent)

    $rect = New-Object System.Drawing.RectangleF 0, 0, $w, $h
    # Deep midnight navy -> royal cobalt -> vibrant cyan-blue gradient
    $c1 = [System.Drawing.Color]::FromArgb(255, 13, 23, 54)
    $c2 = [System.Drawing.Color]::FromArgb(255, 22, 92, 208)
    $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, $c1, $c2, 130.0

    $s = [float][Math]::Min($w, $h)
    if ($rounded) {
        $bgPath = New-RoundedPath 0 0 $w $h ($s * 0.21)
        $g.FillPath($bgBrush, $bgPath)
        $bgPath.Dispose()
    } else {
        $g.FillRectangle($bgBrush, $rect)
    }

    $cx = [float]($w / 2.0)
    # Shift sun/lens upward so there is crisp breathing space above the AUTO pill badge
    $cy = [float]($h * 0.355)

    # Subtle outer circular auto-sync ring around the sun/lens
    $ringR = [float]($s * 0.252)
    $ringPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(145, 125, 211, 252)), ([float][Math]::Max(1.2, $s * 0.030))
    $ringPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $ringPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($ringPen, [float]($cx - $ringR), [float]($cy - $ringR), [float](2 * $ringR), [float](2 * $ringR), 200, 290)

    # 8 crisp white sun rays inside/across the lens ring
    $rayPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([float][Math]::Max(1.3, $s * 0.045))
    $rayPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $rayPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    for ($i = 0; $i -lt 8; $i++) {
        $a = $i * [Math]::PI / 4.0
        $r1 = $s * 0.152
        $r2 = $s * 0.215
        $x1 = $cx + [Math]::Cos($a) * $r1
        $y1 = $cy + [Math]::Sin($a) * $r1
        $x2 = $cx + [Math]::Cos($a) * $r2
        $y2 = $cy + [Math]::Sin($a) * $r2
        $g.DrawLine($rayPen, [float]$x1, [float]$y1, [float]$x2, [float]$y2)
    }

    # Warm golden sun / camera aperture core
    $coreR = [float]($s * 0.108)
    $coreRect = New-Object System.Drawing.RectangleF ([float]($cx - $coreR)), ([float]($cy - $coreR)), ([float](2 * $coreR)), ([float](2 * $coreR))
    $gold1 = [System.Drawing.Color]::FromArgb(255, 254, 240, 138)
    $gold2 = [System.Drawing.Color]::FromArgb(255, 245, 158, 11)
    $coreBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $coreRect, $gold1, $gold2, 45.0
    $g.FillEllipse($coreBrush, $coreRect)

    # Tiny camera lens specular glint inside core for larger sizes
    if ($s -ge 44) {
        $glintR = [float]($coreR * 0.34)
        $glintBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(190, 255, 255, 255))
        $g.FillEllipse($glintBrush, [float]($cx - $coreR * 0.42), [float]($cy - $coreR * 0.42), [float](2 * $glintR), [float](2 * $glintR))
        $glintBrush.Dispose()
    }

    # Prominent high-contrast "AUTO" pill badge across the lower section
    $isTiny = ($s -lt 32)
    $badgeText = if ($isTiny) { "A" } else { "AUTO" }
    $pillW = if ($isTiny) { [float]($s * 0.56) } else { [float][Math]::Min($w * 0.84, $s * 0.78) }
    $pillH = if ($isTiny) { [float]($s * 0.34) } else { [float]($s * 0.235) }
    $pillX = [float]($cx - $pillW / 2.0)
    $pillY = [float]($h * 0.77 - $pillH / 2.0)

    $pillRect = New-Object System.Drawing.RectangleF $pillX, $pillY, $pillW, $pillH
    $pillPath = New-RoundedPath $pillX $pillY $pillW $pillH ($pillH * 0.48)

    $pillC1 = [System.Drawing.Color]::FromArgb(255, 253, 224, 71)
    $pillC2 = [System.Drawing.Color]::FromArgb(255, 245, 158, 11)
    $pillBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $pillRect, $pillC1, $pillC2, 90.0
    $g.FillPath($pillBrush, $pillPath)

    if ($s -ge 40) {
        $pillBorder = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(220, 255, 255, 255)), ([float][Math]::Max(1.0, $s * 0.018))
        $g.DrawPath($pillBorder, $pillPath)
        $pillBorder.Dispose()
    }

    $fontSize = if ($isTiny) { [float][Math]::Max(6.5, $pillH * 0.66) } else { [float][Math]::Max(7.0, $pillH * 0.58) }
    $fontStyle = [System.Drawing.FontStyle]::Bold
    $fontFamily = try { New-Object System.Drawing.FontFamily "Segoe UI Black" } catch { New-Object System.Drawing.FontFamily "Segoe UI" }
    $font = New-Object System.Drawing.Font $fontFamily, $fontSize, $fontStyle, ([System.Drawing.GraphicsUnit]::Pixel)

    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = [System.Drawing.StringAlignment]::Center
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Center

    $txtBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 12, 22, 52))
    $textRect = New-Object System.Drawing.RectangleF $pillX, ($pillY + $pillH * 0.03), $pillW, $pillH
    $g.DrawString($badgeText, $font, $txtBrush, $textRect, $sf)

    $txtBrush.Dispose(); $sf.Dispose(); $font.Dispose(); $fontFamily.Dispose()
    $pillBrush.Dispose(); $pillPath.Dispose(); $coreBrush.Dispose()
    $rayPen.Dispose(); $ringPen.Dispose(); $bgBrush.Dispose(); $g.Dispose()
    return $bmp
}

function Save-Png([int]$w, [int]$h, [string]$path, [bool]$rounded = $false) {
    $bmp = New-IconBitmap $w $h $rounded
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

# Scaled tile assets (scale-100 / 200 / 400)
$scales = @(100, 200, 400)
foreach ($sc in $scales) {
    $f = $sc / 100
    Save-Png ([int](44 * $f))  ([int](44 * $f))  (Join-Path $assets "Square44x44Logo.scale-$sc.png")
    Save-Png ([int](150 * $f)) ([int](150 * $f)) (Join-Path $assets "Square150x150Logo.scale-$sc.png")
    Save-Png ([int](310 * $f)) ([int](150 * $f)) (Join-Path $assets "Wide310x150Logo.scale-$sc.png")
    Save-Png ([int](50 * $f))  ([int](50 * $f))  (Join-Path $assets "StoreLogo.scale-$sc.png")
}

# Taskbar / list icons
foreach ($t in 16, 24, 32, 48, 256) {
    Save-Png $t $t (Join-Path $assets "Square44x44Logo.targetsize-$t.png") $true
    Save-Png $t $t (Join-Path $assets "Square44x44Logo.targetsize-${t}_altform-unplated.png") $true
}

# Store listing logos (uploaded in Partner Center)
Save-Png 300 300 (Join-Path $listing "Logo-300x300.png") $true
Save-Png 1080 1080 (Join-Path $listing "Logo-1080x1080.png") $true

# Multi-size .ico with PNG payloads
$sizes = 16, 32, 48, 256
$pngs = foreach ($sz in $sizes) {
    $ms = New-Object System.IO.MemoryStream
    $bmp = New-IconBitmap $sz $sz $true
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    , $ms.ToArray()
}
$out = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter $out
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $dim = if ($sz -ge 256) { 0 } else { $sz }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$pngs[$i].Length); $bw.Write([UInt32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $assets "AppIcon.ico"), $out.ToArray())

Write-Host "Updated AUTO-badged assets generated in $assets"
