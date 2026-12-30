# 参数化多动作雪碧图生成器：按行加载 idle/walk/happy/work/dizzy 原图（BFS 抠白底），缺失自动回退 idle
# 用法: .\make_spritesheet.ps1 -Id starry-catgirl   （也支持 starry-kitten / starry-puppy / starry-catgirl-sleepy）
param(
    [Parameter(Mandatory=$true)][string]$Id
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

# ---------- C# 快速抠白底助手（与 make_new_pet.ps1 一致） ----------
if (-not ([System.Management.Automation.PSTypeName]'PetImgV2').Type) {
Add-Type -TypeDefinition @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
public static class PetImgV2 {
    public static Bitmap RemoveWhiteBg(string srcPath, int thresh, int feather) {
        using (Bitmap src = new Bitmap(srcPath)) {
            Bitmap bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp)) { g.DrawImage(src, 0, 0, src.Width, src.Height); }
            int w = bmp.Width, h = bmp.Height;
            Rectangle rect = new Rectangle(0, 0, w, h);
            BitmapData d = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            int stride = Math.Abs(d.Stride); int bytes = stride * h;
            byte[] rgb = new byte[bytes];
            Marshal.Copy(d.Scan0, rgb, 0, bytes);
            bool[] isBg = new bool[w * h];
            bool[] seen = new bool[w * h];
            int[] queue = new int[w * h];
            int qh = 0, qt = 0;
            for (int x = 0; x < w; x++) { queue[qt++] = x; seen[x] = true; int p2 = (h - 1) * w + x; queue[qt++] = p2; seen[p2] = true; }
            for (int y = 0; y < h; y++) { int p3 = y * w; if (!seen[p3]) { queue[qt++] = p3; seen[p3] = true; } int p4 = y * w + w - 1; if (!seen[p4]) { queue[qt++] = p4; seen[p4] = true; } }
            while (qh < qt) {
                int p = queue[qh++];
                if (isBg[p]) continue;
                int px = p % w, py = p / w;
                int i = py * stride + px * 4;
                byte b = rgb[i], g2 = rgb[i + 1], r = rgb[i + 2];
                int mn = Math.Min(r, Math.Min(g2, b)); int mx = Math.Max(r, Math.Max(g2, b));
                if (mn >= thresh && (mx - mn) < 28) {
                    isBg[p] = true; rgb[i + 3] = 0;
                    if (px > 0 && !seen[p - 1]) { queue[qt++] = p - 1; seen[p - 1] = true; }
                    if (px < w - 1 && !seen[p + 1]) { queue[qt++] = p + 1; seen[p + 1] = true; }
                    if (py > 0 && !seen[p - w]) { queue[qt++] = p - w; seen[p - w] = true; }
                    if (py < h - 1 && !seen[p + w]) { queue[qt++] = p + w; seen[p + w] = true; }
                }
            }
            for (int y = 1; y < h - 1; y++) {
                for (int x = 1; x < w - 1; x++) {
                    int p = y * w + x;
                    if (isBg[p]) continue;
                    if (!(isBg[p - 1] || isBg[p + 1] || isBg[p - w] || isBg[p + w])) continue;
                    int i = y * stride + x * 4;
                    byte b = rgb[i], g2 = rgb[i + 1], r = rgb[i + 2];
                    int mn = Math.Min(r, Math.Min(g2, b)); int mx = Math.Max(r, Math.Max(g2, b));
                    if (mn >= thresh - feather && (mx - mn) < 35) rgb[i + 3] = 110;
                }
            }
            Marshal.Copy(rgb, 0, d.Scan0, bytes);
            bmp.UnlockBits(d);
            return bmp;
        }
    }
}
"@ -ReferencedAssemblies System.Drawing -ErrorAction Stop
}

# ---------- 源图加载 ----------
$petDir   = Join-Path $env:USERPROFILE ".gemini\config\plugins\antigravity-pet\pets\$Id"
$assetsDir = Join-Path $PSScriptRoot "..\assets\characters"
$idlePath = Join-Path $petDir "idle.png"
if (-not (Test-Path $idlePath)) { throw "缺少 idle.png：$idlePath" }

function Load-Cutout([string]$path) {
    # 抠白底 + 非透明包围盒裁剪，返回 Bitmap
    $bmp = [PetImgV2]::RemoveWhiteBg($path, 225, 24)
    $rect = New-Object System.Drawing.Rectangle(0,0,$bmp.Width,$bmp.Height)
    $d = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $stride = [Math]::Abs($d.Stride)
    $rgb = New-Object byte[] ($stride * $bmp.Height)
    [System.Runtime.InteropServices.Marshal]::Copy($d.Scan0, $rgb, 0, $rgb.Length)
    $bmp.UnlockBits($d)
    $minX = $bmp.Width; $minY = $bmp.Height; $maxX = -1; $maxY = -1
    for ($y = 0; $y -lt $bmp.Height; $y++) {
        for ($x = 0; $x -lt $bmp.Width; $x++) {
            $a = $rgb[$y * $stride + $x * 4 + 3]
            if ($a -gt 20) {
                if ($x -lt $minX) { $minX = $x }; if ($x -gt $maxX) { $maxX = $x }
                if ($y -lt $minY) { $minY = $y }; if ($y -gt $maxY) { $maxY = $y }
            }
        }
    }
    if ($maxX -lt 0) { throw "抠图后无内容：$path" }
    $w = $maxX - $minX + 1; $h = $maxY - $minY + 1
    $out = New-Object System.Drawing.Bitmap($w, $h, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($out)
    $g.DrawImage($bmp, (New-Object System.Drawing.Rectangle(0, 0, $w, $h)), (New-Object System.Drawing.Rectangle($minX, $minY, $w, $h)), [System.Drawing.GraphicsUnit]::Pixel)
    $g.Dispose(); $bmp.Dispose()
    return , $out
}

$imgIdle = [System.Drawing.Bitmap]::FromFile($idlePath)

function Load-Action([string]$name) {
    $p = Join-Path $assetsDir "$Id-$name.jpg"
    $b = $null
    if (Test-Path $p) {
        Write-Host "load: $Id-$name.jpg"
        $b = Load-Cutout $p
    }
    else {
        Write-Host "fallback idle -> $Id-$name"
        $b = $imgIdle
    }
    return , $b
}
$imgWalk  = Load-Action "walk"
$imgHappy = Load-Action "happy"
$imgWork  = Load-Action "work"
$imgDizzy = Load-Action "dizzy"

$dst = Join-Path $petDir "spritesheet.png"
$CW = 192; $CH = 208; $COLS = 8; $ROWS = 11
$sheet = New-Object System.Drawing.Bitmap(($CW * $COLS), ($CH * $ROWS), [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($sheet)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality

# 帧绘制：底部居中锚定，支持选源图/翻转/旋转/缩放/偏移
function DrawFrame([int]$col, [int]$row, [bool]$flipX, [double]$angleDeg, [double]$scaleX, [double]$scaleY, [int]$offX, [int]$offY, [System.Drawing.Bitmap]$srcImg) {
    $g = $script:g
    $cellX = $col * $script:CW; $cellY = $row * $script:CH
    # 目标基尺寸（缩到 78% 高度，留出头顶余量防跳跃截头）
    $baseH = [int]($script:CH * 0.78)
    $baseW = [int]($baseH * $srcImg.Width / $srcImg.Height)
    if ($baseW -gt [int]($script:CW * 0.85)) { $baseW = [int]($script:CW * 0.85); $baseH = [int]($baseW * $srcImg.Height / $srcImg.Width) }
    $dw = [int]($baseW * $scaleX); $dh = [int]($baseH * $scaleY)
    # 底部中心锚定（留 4px 底边）
    $dx = $cellX + [int](($script:CW - $dw) / 2) + $offX
    $dy = $cellY + ($script:CH - $dh) - 4 + $offY

    $state = $g.Save()
    # 裁剪到当前格子，防止溢出到相邻帧
    $g.SetClip((New-Object System.Drawing.Rectangle($cellX, $cellY, $script:CW, $script:CH)))
    # 旋转围绕底部中心
    $pivotX = $cellX + ($script:CW / 2) + $offX
    $pivotY = $cellY + $script:CH - 4 + $offY
    $g.TranslateTransform($pivotX, $pivotY)
    if ($angleDeg -ne 0) { $g.RotateTransform([float]$angleDeg) }
    $g.TranslateTransform(-$pivotX, -$pivotY)
    if ($flipX) {
        $g.TranslateTransform($cellX + ($script:CW / 2) + $offX, 0)
        $g.ScaleTransform(-1, 1)
        $g.TranslateTransform(-($cellX + ($script:CW / 2) + $offX), 0)
    }
    $g.DrawImage($srcImg, $dx, $dy, $dw, $dh)
    $g.Restore($state)
}

# Row 0 idle 呼吸+点头+眨眼 (6 帧)
$breath = @(0.0, 1.5, 3.0, 1.5, 0.0, -1.0)
for ($f = 0; $f -lt 6; $f++) {
    $nod = if ($f -eq 4) { 3 } else { 0 }
    DrawFrame $f 0 $false 0 1.0 (1.0 + $breath[$f] / 100.0) 0 $nod $imgIdle
    # 帧4：眨眼——在眼部区域画一条弧线眼帘
    if ($f -eq 4) {
        $eyeY = 45; $eyeHalfW = 16
        $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(200, 30, 24, 48), 3)
        $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round; $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $frameX = $f * $CW
        foreach ($dx2 in @(74, 118)) {
            $cx = $frameX + $dx2
            $g.DrawArc($pen, ($cx - $eyeHalfW), $eyeY - 6, ($eyeHalfW * 2), 12, 20, 140)
        }
        $pen.Dispose()
    }
}
# Row 1 running-right 弹跳走路 (8 帧，walk 原图朝左 -> 翻转朝右)
$bobs = @(0, -5, -9, -11, -8, -4, -1, 0)
$tilts = @(4, -2, -5, 2, 5, -2, -4, 2)
for ($f = 0; $f -lt 8; $f++) {
    $isHigh = $bobs[$f] -lt -8
    $sq = 1.0; $sx = 1.0
    if ($isHigh) { $sq = 1.03; $sx = 0.98 } else { $sq = 0.99; $sx = 1.01 }
    DrawFrame $f 1 $true $tilts[$f] $sx $sq 0 $bobs[$f] $imgWalk
}
# Row 2 running-left (8 帧，walk 原图朝左，不翻转)
for ($f = 0; $f -lt 8; $f++) {
    $isHigh = $bobs[$f] -lt -8
    $sq = 1.0; $sx = 1.0
    if ($isHigh) { $sq = 1.03; $sx = 0.98 } else { $sq = 0.99; $sx = 1.01 }
    DrawFrame $f 2 $false $tilts[$f] $sx $sq 0 $bobs[$f] $imgWalk
}
# Row 3 waving 摇摆挥手 (4 帧)
$sway = @(-8, 0, 8, 0)
for ($f = 0; $f -lt 4; $f++) { DrawFrame $f 3 $false $sway[$f] 1.02 (1.0 + [math]::Abs($sway[$f]) / 300.0) 0 0 $imgHappy }
# Row 4 jumping 跳跃 (5 帧)
$jumpY = @(3, -18, -28, -10, 2)
$jumpS = @(@(1.06, 0.90), @(0.96, 1.08), @(0.94, 1.10), @(1.04, 0.96), @(1.03, 0.94))
for ($f = 0; $f -lt 5; $f++) { DrawFrame $f 4 $false 0 $jumpS[$f][0] $jumpS[$f][1] 0 $jumpY[$f] $imgHappy }
# Row 5 failed 晕眩摇晃 (8 帧)
for ($f = 0; $f -lt 8; $f++) {
    $ang = 10 * [math]::Sin($f * [math]::PI / 4)
    $ox = [int](4 * [math]::Sin($f * [math]::PI / 4))
    DrawFrame $f 5 $false $ang 1.0 (1.0 - [math]::Abs([math]::Sin($f * [math]::PI / 4)) * 0.03) $ox 0 $imgDizzy
}
# Row 6 waiting 好奇歪头 (6 帧)
$waitT = @(0, 3, 6, 6, 3, 0)
for ($f = 0; $f -lt 6; $f++) { DrawFrame $f 6 $false $waitT[$f] 1.0 1.0 0 ([int]($waitT[$f] / 3)) $imgIdle }
# Row 7 running 忙碌工作 (6 帧) + 全息键盘与代码火花
$workB = @(0, -4, -7, -5, -8, -3)
$kbPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(180, 167, 139, 250)), 1.5
for ($f = 0; $f -lt 6; $f++) {
    DrawFrame $f 7 $false (2 * [math]::Sin($f * [math]::PI / 3)) 1.01 (1.0 - $workB[$f] / 200.0) 0 $workB[$f] $imgWork
    # 全息小键盘（身体前方）
    $kx = $f * $CW + 36; $ky = $CH - 44 + $workB[$f]
    $g.DrawRectangle($kbPen, $kx, $ky, 120, 34)
    $row2Pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(140, 196, 181, 253)), 1
    for ($r2 = 0; $r2 -lt 3; $r2++) { $g.DrawLine($row2Pen, ($kx + 6), ($ky + 7 + $r2 * 10), ($kx + 114), ($ky + 7 + $r2 * 10)) }
    $row2Pen.Dispose()
    # 交替代码火花（金/青）
    $sparkColors = @([System.Drawing.Color]::FromArgb(235, 253, 230, 138), [System.Drawing.Color]::FromArgb(235, 165, 243, 252))
    for ($s2 = 0; $s2 -lt 3; $s2++) {
        $sx2 = $kx + 22 + $s2 * 40 + (2 * [math]::Sin(($f + $s2) * 1.2))
        $sy2 = $ky - 18 - $s2 * 10 - (3 * [math]::Abs([math]::Sin($f * 1.5 + $s2)))
        $brush = New-Object System.Drawing.SolidBrush ($sparkColors[($f + $s2) % 2])
        $g.FillEllipse($brush, [float]$sx2, [float]$sy2, 6, 6)
        $brush.Dispose()
    }
}
$kbPen.Dispose()
# Row 8 review 庆祝 (6 帧) + 升起星星
$cel = @(0, -10, -18, -14, -6, 0)
for ($f = 0; $f -lt 6; $f++) {
    DrawFrame $f 8 $false (4 * [math]::Sin($f * [math]::PI / 3)) 1.0 (1.0 + [math]::Abs($cel[$f]) / 250.0) 0 $cel[$f] $imgHappy
    # 金色上升星星（5颗，错落）
    $starBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(240, 253, 230, 138))
    $starPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(200, 253, 230, 138)), 1
    for ($s3 = 0; $s3 -lt 5; $s3++) {
        $sx3 = $f * $CW + 30 + ($s3 * 33) + (4 * [math]::Sin($s3 * 2.1))
        $sy3 = $CH - 30 - $s3 * 14 - ($f * 6) - ([int](12 * [math]::Abs([math]::Sin($f + $s3))))
        if ($sy3 -lt 12) { $sy3 = 12 }
        $r3 = 4 + ($s3 % 2) * 2
        $pts = @(
            (New-Object System.Drawing.PointF ([float]($sx3 + $r3 * 2), [float]$sy3)),
            (New-Object System.Drawing.PointF ([float]($sx3 + $r3 * 0.6), [float]($sy3 + $r3 * 0.6))),
            (New-Object System.Drawing.PointF ([float]($sx3 + $r3 * 2), [float]($sy3 + $r3 * 1.2))),
            (New-Object System.Drawing.PointF ([float]($sx3 + $r3 * 2.6), [float]($sy3 + $r3 * 0.6)))
        )
        $g.FillPolygon($starBrush, [System.Drawing.PointF[]]$pts)
        $g.DrawLine($starPen, [float]($sx3 + $r3), [float]($sy3 - 4), [float]($sx3 + 3 * $r3), [float]($sy3 - 4))
        $g.DrawLine($starPen, [float]($sx3 + $r3 * 2), [float]($sy3 - 6), [float]($sx3 + $r3 * 2), [float]($sy3 + 2))
    }
    $starPen.Dispose(); $starBrush.Dispose()
}
# Row 9-10 look-directions (16 帧)
for ($f = 0; $f -lt 16; $f++) {
    $row = 9 + [int]($f / 8)
    $col = $f % 8
    $flip = $f -ge 8
    $lean = [math]::Sin(($f % 8) * [math]::PI / 4) * 6
    DrawFrame $col $row $flip $lean 1.0 1.0 ([int]($lean * 0.5)) 0 $imgIdle
}

$g.Dispose()
$sheet.Save($dst, [System.Drawing.Imaging.ImageFormat]::Png)
$sheet.Dispose()
foreach ($im in @($imgWalk, $imgHappy, $imgWork, $imgDizzy)) { if ($im -ne $imgIdle) { $im.Dispose() } }
$imgIdle.Dispose()

# 校验：角落透明 + 尺寸
$chk = [System.Drawing.Bitmap]::FromFile($dst)
Write-Output ("$Id size: {0}x{1}" -f $chk.Width, $chk.Height)
$c1 = $chk.GetPixel(0, 0).A; $c2 = $chk.GetPixel($chk.Width-1, 0).A; $c3 = $chk.GetPixel(0, $chk.Height-1).A; $c4 = $chk.GetPixel($chk.Width-1, $chk.Height-1).A
Write-Output ("corners alpha: {0},{1},{2},{3}" -f $c1, $c2, $c3, $c4)
$nonEmpty = 0
for ($c = 0; $c -lt 8; $c++) { if ($chk.GetPixel($c * $CW + 96, 208 * 0 + 104).A -gt 30) { $nonEmpty++ } }
Write-Output ("idle row non-empty cells: " + $nonEmpty)
$chk.Dispose()
Write-Output "saved: $dst"
