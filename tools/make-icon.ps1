param(
    [string]$OutPath
)

$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = Split-Path -Parent $scriptDir
if ([string]::IsNullOrWhiteSpace($OutPath)) {
    $OutPath = Join-Path $repoRoot "assets\app.ico"
}

$outDir = Split-Path -Parent $OutPath
if (-not [string]::IsNullOrWhiteSpace($outDir)) {
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
}

Add-Type -AssemblyName System.Drawing

function New-RoundedRectPath {
    param(
        [float]$X,
        [float]$Y,
        [float]$Width,
        [float]$Height,
        [float]$Radius
    )
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $r = [Math]::Max(0.1, [Math]::Min($Radius, [Math]::Min($Width, $Height) / 2.0))
    $d = [float]($r * 2.0)
    $path.AddArc($X, $Y, $d, $d, 180, 90)
    $path.AddArc($X + $Width - $d, $Y, $d, $d, 270, 90)
    $path.AddArc($X + $Width - $d, $Y + $Height - $d, $d, $d, 0, 90)
    $path.AddArc($X, $Y + $Height - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function Render-IconBitmap {
    param([int]$Size)

    $bmp = [System.Drawing.Bitmap]::new($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $g.Clear([System.Drawing.Color]::Transparent)

        $outerMargin = if ($Size -le 24) { [float]0.35 } else { [float]($Size * 0.03) }
        $rectSize = [float]($Size - $outerMargin * 2.0)
        $rect = [System.Drawing.RectangleF]::new($outerMargin, $outerMargin, $rectSize, $rectSize)
        $cornerRadius = [float]($rectSize * 0.27)

        $startColor = [System.Drawing.Color]::FromArgb(255, 45, 162, 255) # #2DA2FF (Theme.Light.AppIconStart)
        $endColor   = [System.Drawing.Color]::FromArgb(255, 10, 132, 255) # #0A84FF (Theme.Light.AppIconEnd)

        $bgPath = New-RoundedRectPath -X $rect.X -Y $rect.Y -Width $rect.Width -Height $rect.Height -Radius $cornerRadius
        $grad = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
            $rect,
            $startColor,
            $endColor,
            [System.Drawing.Drawing2D.LinearGradientMode]::ForwardDiagonal
        )
        try {
            $g.FillPath($grad, $bgPath)
        } finally {
            $grad.Dispose()
            $bgPath.Dispose()
        }

        # Subtle top highlight border for crispness on both light and dark taskbars
        $borderWidth = [float][Math]::Max(0.75, $Size / 64.0)
        $borderRect = [System.Drawing.RectangleF]::new(
            [float]($rect.X + $borderWidth * 0.5),
            [float]($rect.Y + $borderWidth * 0.5),
            [float]($rect.Width - $borderWidth),
            [float]($rect.Height - $borderWidth)
        )
        $borderPath = New-RoundedRectPath -X $borderRect.X -Y $borderRect.Y -Width $borderRect.Width -Height $borderRect.Height -Radius ([float]($cornerRadius - $borderWidth * 0.5))
        $borderPen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(42, 255, 255, 255), $borderWidth)
        try {
            $g.DrawPath($borderPen, $borderPath)
        } finally {
            $borderPen.Dispose()
            $borderPath.Dispose()
        }

        # White sun glyph matching GraphicsExtensions.DrawSunGlyph
        $inset = [float]($rectSize * 0.195)
        $box = [System.Drawing.RectangleF]::new(
            [float]($rect.X + $inset),
            [float]($rect.Y + $inset),
            [float]($rect.Width - $inset * 2.0),
            [float]($rect.Height - $inset * 2.0)
        )

        $cx = [float]($box.X + $box.Width / 2.0)
        $cy = [float]($box.Y + $box.Height / 2.0)
        $unit = [float]([Math]::Min($box.Width, $box.Height) / 24.0)
        $stroke = [float][Math]::Max(1.25, $rectSize * (1.85 / 24.0))

        $white = [System.Drawing.Color]::White
        $circlePen = [System.Drawing.Pen]::new($white, $stroke)
        $rayPen = [System.Drawing.Pen]::new($white, $stroke)
        $rayPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $rayPen.EndCap   = [System.Drawing.Drawing2D.LineCap]::Round
        try {
            $centerR = [float](4.2 * $unit)
            $g.DrawEllipse($circlePen, [float]($cx - $centerR), [float]($cy - $centerR), [float]($centerR * 2.0), [float]($centerR * 2.0))

            $inner = [float](7.3 * $unit)
            $outer = [float](9.7 * $unit)
            for ($i = 0; $i -lt 8; $i++) {
                $angle = $i * ([Math]::PI / 4.0)
                $cos = [float][Math]::Cos($angle)
                $sin = [float][Math]::Sin($angle)
                $g.DrawLine(
                    $rayPen,
                    [float]($cx + $cos * $inner),
                    [float]($cy + $sin * $inner),
                    [float]($cx + $cos * $outer),
                    [float]($cy + $sin * $outer)
                )
            }
        } finally {
            $circlePen.Dispose()
            $rayPen.Dispose()
        }
    } finally {
        $g.Dispose()
    }

    return $bmp
}

function ConvertTo-PngBytes {
    param([System.Drawing.Bitmap]$Bitmap)
    $ms = [System.IO.MemoryStream]::new()
    try {
        $Bitmap.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        return ,([byte[]]$ms.ToArray())
    } finally {
        $ms.Dispose()
    }
}

function ConvertTo-DibBytes {
    param([System.Drawing.Bitmap]$Bitmap)
    $w = $Bitmap.Width
    $h = $Bitmap.Height
    $rect = [System.Drawing.Rectangle]::new(0, 0, $w, $h)
    $data = $Bitmap.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $stride = [Math]::Abs($data.Stride)
    $raw = [byte[]]::new($stride * $h)
    try {
        [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $raw, 0, $raw.Length)
    } finally {
        $Bitmap.UnlockBits($data)
    }

    $xorSize = $w * $h * 4
    $andRowBytes = [int](([Math]::Floor(($w + 31) / 32)) * 4)
    $andSize = $andRowBytes * $h

    $ms = [System.IO.MemoryStream]::new(40 + $xorSize + $andSize)
    $bw = [System.IO.BinaryWriter]::new($ms)
    try {
        # BITMAPINFOHEADER (40 bytes)
        $bw.Write([uint32]40)                 # biSize
        $bw.Write([int32]$w)                  # biWidth
        $bw.Write([int32]($h * 2))            # biHeight (XOR + AND)
        $bw.Write([uint16]1)                  # biPlanes
        $bw.Write([uint16]32)                 # biBitCount
        $bw.Write([uint32]0)                  # biCompression (BI_RGB)
        $bw.Write([uint32]($xorSize + $andSize))
        $bw.Write([int32]0)
        $bw.Write([int32]0)
        $bw.Write([uint32]0)
        $bw.Write([uint32]0)

        # Bottom-up BGRA XOR pixels
        for ($y = $h - 1; $y -ge 0; $y--) {
            $rowOffset = $y * $stride
            $bw.Write($raw, $rowOffset, $w * 4)
        }

        # Bottom-up 1bpp AND mask (1 = transparent where alpha == 0)
        for ($y = $h - 1; $y -ge 0; $y--) {
            $andRow = [byte[]]::new($andRowBytes)
            $rowOffset = $y * $stride
            for ($x = 0; $x -lt $w; $x++) {
                $alpha = $raw[$rowOffset + $x * 4 + 3]
                if ($alpha -eq 0) {
                    $byteIdx = [int][Math]::Floor($x / 8)
                    $bitMask = [byte](1 -shl (7 - ($x % 8)))
                    $andRow[$byteIdx] = $andRow[$byteIdx] -bor $bitMask
                }
            }
            $bw.Write($andRow)
        }

        $bw.Flush()
        return ,([byte[]]$ms.ToArray())
    } finally {
        $bw.Dispose()
        $ms.Dispose()
    }
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$entries = [System.Collections.Generic.List[object]]::new()

foreach ($s in $sizes) {
    $bmp = Render-IconBitmap -Size $s
    try {
        [byte[]]$payload = if ($s -ge 256) { ConvertTo-PngBytes -Bitmap $bmp } else { ConvertTo-DibBytes -Bitmap $bmp }
        $entries.Add([PSCustomObject]@{
            Size    = $s
            Payload = $payload
        })
    } finally {
        $bmp.Dispose()
    }
}

$fs = [System.IO.File]::Create($OutPath)
$writer = [System.IO.BinaryWriter]::new($fs)
try {
    # ICONDIR header
    $writer.Write([uint16]0)              # Reserved
    $writer.Write([uint16]1)              # Type = 1 (ICO)
    $writer.Write([uint16]$entries.Count) # Count

    $offset = 6 + (16 * $entries.Count)
    foreach ($entry in $entries) {
        $dimByte = if ($entry.Size -ge 256) { [byte]0 } else { [byte]$entry.Size }
        $writer.Write($dimByte)                     # bWidth
        $writer.Write($dimByte)                     # bHeight
        $writer.Write([byte]0)                      # bColorCount
        $writer.Write([byte]0)                      # bReserved
        $writer.Write([uint16]1)                    # wPlanes
        $writer.Write([uint16]32)                   # wBitCount
        $writer.Write([uint32]$entry.Payload.Length)# dwBytesInRes
        $writer.Write([uint32]$offset)              # dwImageOffset
        $offset += $entry.Payload.Length
    }

    foreach ($entry in $entries) {
        [byte[]]$bytes = $entry.Payload
        $writer.Write($bytes, 0, $bytes.Length)
    }
} finally {
    $writer.Dispose()
    $fs.Dispose()
}

Write-Host "Generated multi-size icon ($($sizes -join ', ')): $OutPath"
