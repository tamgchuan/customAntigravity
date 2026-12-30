# 2D 透明桌宠 v3：先转 32bppArgb 再抠除（修复 alpha 丢失）
Add-Type -AssemblyName System.Drawing
$src = "C:\Users\EDY\.gemini\antigravity\brain\353a885f-c933-497f-97db-b1b88f0c72c1\chibi_catgirl_pet_white_1798538779728.jpg"
$dst = "C:\Users\EDY\.gemini\config\plugins\antigravity-pet\pets\starry-catgirl\idle.png"
New-Item -ItemType Directory -Force -Path (Split-Path $dst) | Out-Null

# 1) 先把 jpg 复制到全新的 32bppArgb 位图（关键：否则 alpha 修改会被丢弃）
$srcBmp = [System.Drawing.Bitmap]::FromFile($src)
$w = $srcBmp.Width; $h = $srcBmp.Height
$bmp = New-Object System.Drawing.Bitmap($w, $h, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g0 = [System.Drawing.Graphics]::FromImage($bmp)
$g0.DrawImage($srcBmp, 0, 0, $w, $h)
$g0.Dispose(); $srcBmp.Dispose()

$rect = New-Object System.Drawing.Rectangle(0, 0, $w, $h)
$data = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadWrite, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$stride = $data.Stride
$total = $stride * $h
$bytes = [byte[]]::new($total)
[System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $bytes, 0, $total)

function GetPx($x, $y) { $i = $y * $stride + $x * 4; @($bytes[$i], $bytes[$i+1], $bytes[$i+2], $bytes[$i+3]) }

# 2) 四角采样背景色
$c1 = GetPx 0 0; $c2 = GetPx ($w-1) 0; $c3 = GetPx 0 ($h-1); $c4 = GetPx ($w-1) ($h-1)
$bgR = [int](($c1[0]+$c2[0]+$c3[0]+$c4[0]) / 4)
$bgG = [int](($c1[1]+$c2[1]+$c3[1]+$c4[1]) / 4)
$bgB = [int](($c1[2]+$c2[2]+$c3[2]+$c4[2]) / 4)
$TOL = 32
Write-Output "bg = ($bgR, $bgG, $bgB), size = ${w}x${h}"

# 3) BFS 从整条边框（四边全部像素）出发，顺带处理手脚/发丝间的封闭白洞
$mark = [byte[]]::new($w * $h)
$queue = New-Object 'System.Collections.Generic.Queue[long]'
for ($x = 0; $x -lt $w; $x++) {
    foreach ($yy in @(0, ($h - 1))) {
        $p = [long]($yy * $w + $x)
        if ($mark[$p] -eq 0) { $queue.Enqueue($p); $mark[$p] = 1 }
    }
}
for ($y = 0; $y -lt $h; $y++) {
    foreach ($xx in @(0, ($w - 1))) {
        $p = [long]($y * $w + $xx)
        if ($mark[$p] -eq 0) { $queue.Enqueue($p); $mark[$p] = 1 }
    }
}

$marked = 0
while ($queue.Count -gt 0) {
    $p = $queue.Dequeue()
    $px = [int]($p % $w); $py = [int]($p / $w)
    $i = $py * $stride + $px * 4
    if ([math]::Abs($bytes[$i] - $bgR) -le $TOL -and [math]::Abs($bytes[$i+1] - $bgG) -le $TOL -and [math]::Abs($bytes[$i+2] - $bgB) -le $TOL) {
        $mark[$p] = 2
        $marked++
        if ($px -gt 0 -and $mark[$p-1] -eq 0) { $queue.Enqueue($p - 1); $mark[$p-1] = 1 }
        if ($px -lt $w-1 -and $mark[$p+1] -eq 0) { $queue.Enqueue($p + 1); $mark[$p+1] = 1 }
        if ($py -gt 0 -and $mark[$p-$w] -eq 0) { $queue.Enqueue($p - $w); $mark[$p-$w] = 1 }
        if ($py -lt $h-1 -and $mark[$p+$w] -eq 0) { $queue.Enqueue($p + $w); $mark[$p+$w] = 1 }
    }
}
Write-Output "background pixels: $marked / $($w * $h)"

# 4) 置透明 + 边缘柔化 + 白边消除
for ($y = 0; $y -lt $h; $y++) {
    for ($x = 0; $x -lt $w; $x++) {
        $p = $y * $w + $x
        if ($mark[$p] -eq 2) {
            $bytes[$y * $stride + $x * 4 + 3] = 0
        } elseif ($mark[$p] -eq 0) {
            $nExt = 0
            if ($x -gt 0 -and $mark[$p-1] -eq 2) { $nExt++ }
            if ($x -lt $w-1 -and $mark[$p+1] -eq 2) { $nExt++ }
            if ($y -gt 0 -and $mark[$p-$w] -eq 2) { $nExt++ }
            if ($y -lt $h-1 -and $mark[$p+$w] -eq 2) { $nExt++ }
            if ($nExt -gt 0) {
                $a = [math]::Max(120, 255 - 45 * $nExt)
                $bytes[$y * $stride + $x * 4 + 3] = [int]$a
            }
        }
    }
}
# 白边消除：把邻近透明区的近白色像素也压透明（2 轮）
for ($round = 0; $round -lt 2; $round++) {
    $toClear = New-Object System.Collections.Generic.List[long]
    for ($y = 0; $y -lt $h; $y++) {
        for ($x = 0; $x -lt $w; $x++) {
            $i = $y * $stride + $x * 4
            if ($bytes[$i+3] -gt 0 -and $bytes[$i] -gt 240 -and $bytes[$i+1] -gt 240 -and $bytes[$i+2] -gt 240) {
                $nearTransparent = $false
                if ($x -gt 0 -and $bytes[$i-4+3] -eq 0) { $nearTransparent = $true }
                if ($x -lt $w-1 -and $bytes[$i+4+3] -eq 0) { $nearTransparent = $true }
                if ($y -gt 0 -and $bytes[$i-$stride+3] -eq 0) { $nearTransparent = $true }
                if ($y -lt $h-1 -and $bytes[$i+$stride+3] -eq 0) { $nearTransparent = $true }
                if ($nearTransparent) { $toClear.Add([long]($y * $w + $x)) }
            }
        }
    }
    foreach ($p in $toClear) {
        $py = [int]($p / $w); $px = [int]($p % $w)
        $idx = $py * $stride + $px * 4 + 3
        if ($idx -ge 0 -and $idx -lt $total) { $bytes[$idx] = 0 }
    }
    Write-Output "white-fringe round ${round}: cleared $($toClear.Count) px"
}
[System.Runtime.InteropServices.Marshal]::Copy($bytes, 0, $data.Scan0, $total)
$bmp.UnlockBits($data)

# 5) 透明边界框
$minX = $w; $minY = $h; $maxX = -1; $maxY = -1
for ($y = 0; $y -lt $h; $y++) {
    for ($x = 0; $x -lt $w; $x++) {
        if ($bytes[$y * $stride + $x * 4 + 3] -gt 10) {
            if ($x -lt $minX) { $minX = $x }
            if ($x -gt $maxX) { $maxX = $x }
            if ($y -lt $minY) { $minY = $y }
            if ($y -gt $maxY) { $maxY = $y }
        }
    }
}
$bw = $maxX - $minX + 1; $bh = $maxY - $minY + 1
Write-Output "bbox = ${bw}x${bh} at ($minX, $minY)"
if ($bw -le 0 -or $bh -le 0) { throw "cutout empty" }

# 6) 裁剪缩放到 512x512 底部对齐
$crop = New-Object System.Drawing.Rectangle($minX, $minY, $bw, $bh)
$cropped = $bmp.Clone($crop, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$scale = [math]::Min(512 / $bw, 512 / $bh)
$nw = [int]($bw * $scale); $nh = [int]($bh * $scale)
$canvas = New-Object System.Drawing.Bitmap(512, 512, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($canvas)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
$g.DrawImage($cropped, [int]((512 - $nw) / 2), 512 - $nh, $nw, $nh)
$g.Dispose()
$canvas.Save($dst, [System.Drawing.Imaging.ImageFormat]::Png)
$canvas.Dispose(); $cropped.Dispose(); $bmp.Dispose()

# 7) 验证角落 alpha == 0
$chk = [System.Drawing.Bitmap]::FromFile($dst)
$a00 = $chk.GetPixel(0, 0).A
$chk.Dispose()
Write-Output "corner alpha = $a00 (must be 0)"
if ($a00 -ne 0) { throw "FAIL: corner not transparent" }
Write-Output "saved: $dst"
