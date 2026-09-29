<#
    アプリのアイコン (.ico) を生成する。
    図柄は「調査結果（書類）を虫眼鏡で確認する」。Microsoft 等の公式アイコンは使わず自前で描く。

        powershell -ExecutionPolicy Bypass -File build\make-icon.ps1 [-OutPath src\SpecViewer.App\app.ico]
#>
[CmdletBinding()]
param(
    [string] $OutPath
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
if (-not $OutPath) { $OutPath = Join-Path $root 'src\SpecViewer.App\app.ico' }

function New-IconBitmap([int] $size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = $size / 256.0

    # 下地（アプリの配色 #2B6CB0 → #1F4E79 のグラデーション、角丸）
    $rect = New-Object System.Drawing.RectangleF 0, 0, $size, $size
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.Color]::FromArgb(255, 43, 108, 176),
        [System.Drawing.Color]::FromArgb(255, 21, 61, 97),
        60.0)
    $r = [Math]::Max(4, [int](54 * $s))
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, $r, $r, 180, 90)
    $path.AddArc($size - $r, 0, $r, $r, 270, 90)
    $path.AddArc($size - $r, $size - $r, $r, $r, 0, 90)
    $path.AddArc(0, $size - $r, $r, $r, 90, 90)
    $path.CloseFigure()
    $g.FillPath($bg, $path)

    # 書類（白いページ）
    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
    $pageX = 44 * $s; $pageY = 36 * $s; $pageW = 126 * $s; $pageH = 166 * $s
    $pr = [Math]::Max(2, [int](12 * $s))
    $page = New-Object System.Drawing.Drawing2D.GraphicsPath
    $page.AddArc($pageX, $pageY, $pr, $pr, 180, 90)
    $page.AddArc($pageX + $pageW - $pr, $pageY, $pr, $pr, 270, 90)
    $page.AddArc($pageX + $pageW - $pr, $pageY + $pageH - $pr, $pr, $pr, 0, 90)
    $page.AddArc($pageX, $pageY + $pageH - $pr, $pr, $pr, 90, 90)
    $page.CloseFigure()
    $g.FillPath($white, $page)

    # 見出し帯（濃紺）と本文の行（淡いグレー）
    $accent = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 31, 78, 121))
    $lineBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 189, 200, 214))
    $lx = $pageX + 16 * $s
    $lh = [Math]::Max(1.0, 12 * $s)
    $g.FillRectangle($accent, [float]$lx, [float]($pageY + 20 * $s), [float](62 * $s), [float]($lh + 2 * $s))
    foreach ($row in @(52, 78, 104, 130)) {
        $w = if ($row -eq 130) { 62 } else { 94 }
        $g.FillRectangle($lineBrush, [float]$lx, [float]($pageY + $row * $s), [float]($w * $s), [float]$lh)
    }

    # 虫眼鏡（右下に重ねる）
    $cx = 172 * $s; $cy = 168 * $s; $rad = 52 * $s
    $glass = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(235, 232, 243, 252))
    $g.FillEllipse($glass, [float]($cx - $rad), [float]($cy - $rad), [float]($rad * 2), [float]($rad * 2))

    $ringPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([float][Math]::Max(1.5, 18 * $s))
    $g.DrawEllipse($ringPen, [float]($cx - $rad), [float]($cy - $rad), [float]($rad * 2), [float]($rad * 2))

    $handlePen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([float][Math]::Max(1.5, 22 * $s))
    $handlePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $handlePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $d = $rad * 0.72
    $g.DrawLine($handlePen, [float]($cx + $d), [float]($cy + $d), [float](226 * $s), [float](222 * $s))

    # レンズの中のチェック（確認できた、の意）
    if ($size -ge 32) {
        $checkPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 31, 78, 121)), ([float](14 * $s))
        $checkPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $checkPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $g.DrawLine($checkPen, [float]($cx - 22 * $s), [float]($cy + 2 * $s), [float]($cx - 4 * $s), [float]($cy + 20 * $s))
        $g.DrawLine($checkPen, [float]($cx - 4 * $s), [float]($cy + 20 * $s), [float]($cx + 24 * $s), [float]($cy - 20 * $s))
        $checkPen.Dispose()
    }

    $handlePen.Dispose(); $ringPen.Dispose(); $glass.Dispose()
    $lineBrush.Dispose(); $accent.Dispose(); $white.Dispose()
    $page.Dispose(); $path.Dispose(); $bg.Dispose(); $g.Dispose()
    return $bmp
}

# ICO は PNG を並べたコンテナとして組み立てる（Windows Vista 以降が対応）。
$sizes = @(16, 24, 32, 48, 64, 128, 256)
$pngs = @()
foreach ($size in $sizes) {
    $bmp = New-IconBitmap $size
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += , $ms.ToArray()
    $ms.Dispose(); $bmp.Dispose()
}

$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([uint16]0)
$w.Write([uint16]1)
$w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $size = $sizes[$i]
    $w.Write([byte]$(if ($size -ge 256) { 0 } else { $size }))
    $w.Write([byte]$(if ($size -ge 256) { 0 } else { $size }))
    $w.Write([byte]0)
    $w.Write([byte]0)
    $w.Write([uint16]1)
    $w.Write([uint16]32)
    $w.Write([uint32]$pngs[$i].Length)
    $w.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($png in $pngs) { $w.Write($png) }
$w.Flush()

$dir = Split-Path -Parent $OutPath
if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Force $dir | Out-Null }
[System.IO.File]::WriteAllBytes($OutPath, $out.ToArray())
$w.Dispose(); $out.Dispose()

# 確認用に 256px の PNG も出す
$preview = Join-Path (Split-Path -Parent $OutPath) 'app-icon-preview.png'
$bmp = New-IconBitmap 256
$bmp.Save($preview, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()

Write-Host "icon written: $OutPath ($((Get-Item $OutPath).Length) bytes, $($sizes.Count) sizes)"
Write-Host "preview     : $preview"
