#Requires -Version 5.1
param(
    [string]$OutputPath = (Join-Path (Split-Path -Parent $PSScriptRoot) "src\LocalMacStudio.App\Assets\app.ico")
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-IconBitmap {
    param([int]$Size)

    $bmp = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.Clear([System.Drawing.Color]::Transparent)

        $s = [float]$Size
        $pad = $s * 0.06
        $w = $s - (2 * $pad)
        $r = $s * 0.22

        # Rounded background path
        $bgPath = New-Object System.Drawing.Drawing2D.GraphicsPath
        $bgPath.AddArc($pad, $pad, $r, $r, 180, 90)
        $bgPath.AddArc($pad + $w - $r, $pad, $r, $r, 270, 90)
        $bgPath.AddArc($pad + $w - $r, $pad + $w - $r, $r, $r, 0, 90)
        $bgPath.AddArc($pad, $pad + $w - $r, $r, $r, 90, 90)
        $bgPath.CloseFigure()

        $bgRect = New-Object System.Drawing.RectangleF($pad, $pad, $w, $w)
        $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            $bgRect,
            [System.Drawing.Color]::FromArgb(255, 15, 23, 42),
            [System.Drawing.Color]::FromArgb(255, 30, 58, 138),
            45.0)
        $g.FillPath($bgBrush, $bgPath)

        $borderPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(220, 56, 189, 248), [Math]::Max(1.0, $s * 0.032))
        $g.DrawPath($borderPen, $bgPath)

        # Hexagonal / Shield core emblem
        $cx = $s * 0.5
        $cy = $s * 0.44
        $hexR = $s * 0.24
        $hexPts = New-Object System.Drawing.PointF[] 6
        for ($i = 0; $i -lt 6; $i++) {
            $angle = ([Math]::PI / 180.0) * (60 * $i - 90)
            $hexPts[$i] = New-Object System.Drawing.PointF(
                [float]($cx + $hexR * [Math]::Cos($angle)),
                [float]($cy + $hexR * [Math]::Sin($angle)))
        }

        $hexBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            (New-Object System.Drawing.RectangleF(($cx - $hexR), ($cy - $hexR), ($hexR * 2), ($hexR * 2))),
            [System.Drawing.Color]::FromArgb(255, 56, 189, 248),
            [System.Drawing.Color]::FromArgb(255, 37, 99, 235),
            90.0)
        $g.FillPolygon($hexBrush, $hexPts)

        $hexPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(240, 224, 242, 254), [Math]::Max(1.0, $s * 0.025))
        $g.DrawPolygon($hexPen, $hexPts)

        # Crisp white "M" network pulse inside hexagon (only draw detail cleanly when Size >= 24)
        $lineW = [Math]::Max(1.5, $s * 0.055)
        $mPen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $lineW)
        $mPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $mPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $mPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round

        $mPts = [System.Drawing.PointF[]]@(
            (New-Object System.Drawing.PointF([float]($cx - $s * 0.115), [float]($cy + $s * 0.08))),
            (New-Object System.Drawing.PointF([float]($cx - $s * 0.115), [float]($cy - $s * 0.07))),
            (New-Object System.Drawing.PointF([float]$cx, [float]($cy + $s * 0.02))),
            (New-Object System.Drawing.PointF([float]($cx + $s * 0.115), [float]($cy - $s * 0.07))),
            (New-Object System.Drawing.PointF([float]($cx + $s * 0.115), [float]($cy + $s * 0.08)))
        )
        $g.DrawLines($mPen, $mPts)

        # Bottom Ethernet / NIC pin connectors (3 glowing cyan nodes)
        $busY = $s * 0.78
        $busPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(230, 56, 189, 248), [Math]::Max(1.0, $s * 0.032))
        $g.DrawLine($busPen, [float]($s * 0.28), [float]$busY, [float]($s * 0.72), [float]$busY)
        $g.DrawLine($busPen, [float]$cx, [float]($cy + $hexR), [float]$cx, [float]$busY)

        $nodeR = [Math]::Max(1.5, $s * 0.045)
        $nodeBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 52, 211, 153))
        foreach ($nx in @(([float]($s * 0.28)), ([float]$cx), ([float]($s * 0.72)))) {
            $g.FillEllipse($nodeBrush, [float]($nx - $nodeR), [float]($busY - $nodeR), [float]($nodeR * 2), [float]($nodeR * 2))
        }

        $bgBrush.Dispose(); $borderPen.Dispose(); $bgPath.Dispose()
        $hexBrush.Dispose(); $hexPen.Dispose(); $mPen.Dispose()
        $busPen.Dispose(); $nodeBrush.Dispose()
    }
    finally {
        $g.Dispose()
    }

    return $bmp
}

$outDir = Split-Path -Parent $OutputPath
New-Item -ItemType Directory -Path $outDir -Force | Out-Null

$sizes = @(16, 32, 48, 64, 128, 256)
$pngStreams = New-Object System.Collections.Generic.List[byte[]]

foreach ($sz in $sizes) {
    $bmp = New-IconBitmap -Size $sz
    $ms = New-Object System.IO.MemoryStream
    try {
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $pngStreams.Add($ms.ToArray())
    }
    finally {
        $ms.Dispose()
        $bmp.Dispose()
    }
}

# Write multi-resolution PNG-encoded ICO container
$fs = [System.IO.File]::Create($OutputPath)
$bw = New-Object System.IO.BinaryWriter($fs)
try {
    # ICONDIR header: Reserved (0), Type (1 = Icon), Count
    $bw.Write([uint16]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]$sizes.Count)

    $offset = 6 + (16 * $sizes.Count)
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $sz = $sizes[$i]
        $data = $pngStreams[$i]
        $dimByte = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
        $bw.Write($dimByte)              # Width
        $bw.Write($dimByte)              # Height
        $bw.Write([byte]0)               # ColorCount
        $bw.Write([byte]0)               # Reserved
        $bw.Write([uint16]1)             # Planes
        $bw.Write([uint16]32)            # BitCount
        $bw.Write([uint32]$data.Length)  # BytesInRes
        $bw.Write([uint32]$offset)       # ImageOffset
        $offset += $data.Length
    }

    for ($i = 0; $i -lt $pngStreams.Count; $i++) {
        $bw.Write($pngStreams[$i])
    }
}
finally {
    $bw.Dispose()
    $fs.Dispose()
}

Write-Host "Generated multi-resolution icon at: $OutputPath ($((Get-Item $OutputPath).Length) bytes)" -ForegroundColor Green
