# 星夜猫娘 8x11 动画雪碧图生成器（1536x2288, 192x208/格）
Add-Type -AssemblyName System.Drawing
$src = Join-Path $env:USERPROFILE '.gemini\config\plugins\antigravity-pet\pets\starry-catgirl\idle.png'
$dst = Join-Path $env:USERPROFILE '.gemini\config\plugins\antigravity-pet\pets\starry-catgirl\spritesheet.png'

$CW = 192; $CH = 208; $COLS = 8; $ROWS = 11
$img = [System.Drawing.Bitmap]::FromFile($src)

$sheet = New-Object System.Drawing.Bitmap(($CW * $COLS), ($CH * $ROWS), [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($sheet)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality

# 帧绘制：底部居中锚定，支持翻转/旋转/缩放/偏移
function DrawFrame([int]$col, [int]$row, [bool]$flipX, [double]$angleDeg, [double]$scaleX, [double]$scaleY, [int]$offX, [int]$offY) {
    $g = $script:g; $img = $script:img
    $cellX = $col * $script:CW; $cellY = $row * $script:CH
    # 目标基尺寸（缩到 78% 高度，留出头顶余量防跳跃截头）
    $baseH = [int]($script:CH * 0.78)
    $baseW = [int]($baseH * $img.Width / $img.Height)
    if ($baseW -gt [int]($script:CW * 0.85)) { $baseW = [int]($script:CW * 0.85); $baseH = [int]($baseW * $img.Height / $img.Width) }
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
    $g.DrawImage($img, $dx, $dy, $dw, $dh)
    $g.Restore($state)
}

# Row 0 idle 呼吸+点头+眨眼 (6 帧)
$breath = @(0.0, 1.5, 3.0, 1.5, 0.0, -1.0)
for ($f = 0; $f -lt 6; $f++) {
    $nod = if ($f -eq 4) { 3 } else { 0 }
    DrawFrame $f 0 $false 0 1.0 (1.0 + $breath[$f] / 100.0) 0 $nod
    # 帧4：眨眼——在眼部区域画一条弧线眼帘
    if ($f -eq 4) {
        $eyeY = 45; $eyeHalfW = 16
        $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(200, 30, 24, 48), 3)
        $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round; $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $frameX = $f * $CW
        foreach ($dx in @(74, 118)) {
            $cx = $frameX + $dx
            $g.DrawArc($pen, ($cx - $eyeHalfW), $eyeY - 6, ($eyeHalfW * 2), 12, 20, 140)
        }
        $pen.Dispose()
    }
}
# Row 1 running-right 弹跳走路 (8 帧)
$bobs = @(0, -5, -9, -11, -8, -4, -1, 0)
$tilts = @(4, -2, -5, 2, 5, -2, -4, 2)
for ($f = 0; $f -lt 8; $f++) {
    $isHigh = $bobs[$f] -lt -8
    $sq = 1.0; $sx = 1.0
    if ($isHigh) { $sq = 1.03; $sx = 0.98 } else { $sq = 0.99; $sx = 1.01 }
    DrawFrame $f 1 $false $tilts[$f] $sx $sq 0 $bobs[$f]
}
# Row 2 running-left (8 帧, 翻转)
for ($f = 0; $f -lt 8; $f++) {
    $isHigh = $bobs[$f] -lt -8
    $sq = 1.0; $sx = 1.0
    if ($isHigh) { $sq = 1.03; $sx = 0.98 } else { $sq = 0.99; $sx = 1.01 }
    DrawFrame $f 2 $true $tilts[$f] $sx $sq 0 $bobs[$f]
}
# Row 3 waving 摇摆挥手 (4 帧)
$sway = @(-8, 0, 8, 0)
for ($f = 0; $f -lt 4; $f++) { DrawFrame $f 3 $false $sway[$f] 1.02 (1.0 + [math]::Abs($sway[$f]) / 300.0) 0 0 }
# Row 4 jumping 跳跃 (5 帧)
$jumpY = @(3, -18, -28, -10, 2)
$jumpS = @(@(1.06, 0.90), @(0.96, 1.08), @(0.94, 1.10), @(1.04, 0.96), @(1.03, 0.94))
for ($f = 0; $f -lt 5; $f++) { DrawFrame $f 4 $false 0 $jumpS[$f][0] $jumpS[$f][1] 0 $jumpY[$f] }
# Row 5 failed 晕眩摇晃 (8 帧)
for ($f = 0; $f -lt 8; $f++) {
    $ang = 10 * [math]::Sin($f * [math]::PI / 4)
    $ox = [int](4 * [math]::Sin($f * [math]::PI / 4))
    DrawFrame $f 5 $false $ang 1.0 (1.0 - [math]::Abs([math]::Sin($f * [math]::PI / 4)) * 0.03) $ox 0
}
# Row 6 waiting 好奇歪头 (6 帧)
$waitT = @(0, 3, 6, 6, 3, 0)
for ($f = 0; $f -lt 6; $f++) { DrawFrame $f 6 $false $waitT[$f] 1.0 1.0 0 ([int]($waitT[$f] / 3)) }
# Row 7 running 忙碌敲键盘 (6 帧) + 全息键盘与代码火花
$workB = @(0, -4, -7, -5, -8, -3)
$kbPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(180, 167, 139, 250)), 1.5
for ($f = 0; $f -lt 6; $f++) {
    DrawFrame $f 7 $false (2 * [math]::Sin($f * [math]::PI / 3)) 1.01 (1.0 - $workB[$f] / 200.0) 0 $workB[$f]
    # 全息小键盘（身体前方）
    $kx = $f * $CW + 36; $ky = $CH - 44 + $workB[$f]
    $g.DrawRectangle($kbPen, $kx, $ky, 120, 34)
    $row2Pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(140, 196, 181, 253)), 1
    for ($r2 = 0; $r2 -lt 3; $r2++) { $g.DrawLine($row2Pen, ($kx + 6), ($ky + 7 + $r2 * 10), ($kx + 114), ($ky + 7 + $r2 * 10)) }
    $row2Pen.Dispose()
    # 交替代码火花（金/青）
    $sparkColors = @([System.Drawing.Color]::FromArgb(235, 253, 230, 138), [System.Drawing.Color]::FromArgb(235, 165, 243, 252))
    for ($s2 = 0; $s2 -lt 3; $s2++) {
        $sx = $kx + 22 + $s2 * 40 + (2 * [math]::Sin(($f + $s2) * 1.2))
        $sy = $ky - 18 - $s2 * 10 - (3 * [math]::Abs([math]::Sin($f * 1.5 + $s2)))
        $brush = New-Object System.Drawing.SolidBrush ($sparkColors[($f + $s2) % 2])
        $g.FillEllipse($brush, [float]$sx, [float]$sy, 6, 6)
        $brush.Dispose()
    }
}
$kbPen.Dispose()
# Row 8 review 庆祝 (6 帧) + 升起星星
$cel = @(0, -10, -18, -14, -6, 0)
for ($f = 0; $f -lt 6; $f++) {
    DrawFrame $f 8 $false (4 * [math]::Sin($f * [math]::PI / 3)) 1.0 (1.0 + [math]::Abs($cel[$f]) / 250.0) 0 $cel[$f]
    # 金色上升星星（5颗，错落）
    $starBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(240, 253, 230, 138))
    $starPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(200, 253, 230, 138)), 1
    for ($s3 = 0; $s3 -lt 5; $s3++) {
        $sx = $f * $CW + 30 + ($s3 * 33) + (4 * [math]::Sin($s3 * 2.1))
        $sy = $CH - 30 - $s3 * 14 - ($f * 6) - ([int](12 * [math]::Abs([math]::Sin($f + $s3))))
        if ($sy -lt 12) { $sy = 12 }
        $r3 = 4 + ($s3 % 2) * 2
        $pts = @(
            (New-Object System.Drawing.PointF ([float]($sx + $r3 * 2), [float]$sy)),
            (New-Object System.Drawing.PointF ([float]($sx + $r3 * 0.6), [float]($sy + $r3 * 0.6))),
            (New-Object System.Drawing.PointF ([float]($sx + $r3 * 2), [float]($sy + $r3 * 1.2))),
            (New-Object System.Drawing.PointF ([float]($sx + $r3 * 2.6), [float]($sy + $r3 * 0.6)))
        )
        $g.FillPolygon($starBrush, [System.Drawing.PointF[]]$pts)
        $g.DrawLine($starPen, [float]($sx + $r3), [float]($sy - 4), [float]($sx + 3 * $r3), [float]($sy - 4))
        $g.DrawLine($starPen, [float]($sx + $r3 * 2), [float]($sy - 6), [float]($sx + $r3 * 2), [float]($sy + 2))
    }
    $starPen.Dispose(); $starBrush.Dispose()
}
# Row 9-10 look-directions (16 帧)
for ($f = 0; $f -lt 16; $f++) {
    $row = 9 + [int]($f / 8)
    $col = $f % 8
    $flip = $f -ge 8
    $lean = [math]::Sin(($f % 8) * [math]::PI / 4) * 6
    DrawFrame $col $row $flip $lean 1.0 1.0 ([int]($lean * 0.5)) 0
}

$g.Dispose()
$sheet.Save($dst, [System.Drawing.Imaging.ImageFormat]::Png)
$sheet.Dispose(); $img.Dispose()

# 校验：角落透明 + 尺寸
$chk = [System.Drawing.Bitmap]::FromFile($dst)
Write-Output ("size: {0}x{1}" -f $chk.Width, $chk.Height)
$px = $chk.GetPixel(0, 0); Write-Output ("corner alpha: " + $px.A)
$nonEmpty = 0
for ($c = 0; $c -lt 8; $c++) { if ($chk.GetPixel($c * $CW + 96, 208 * 0 + 104).A -gt 30) { $nonEmpty++ } }
Write-Output ("idle row non-empty cells: " + $nonEmpty)
$chk.Dispose()
Write-Output "saved: $dst"
