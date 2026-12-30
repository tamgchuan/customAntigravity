# 参数化星夜系皮肤生成管线：抠白底 -> idle.png -> 8x11 spritesheet -> 专属音效 -> pet.json
# 用法: .\make_new_pet.ps1 -Src <立绘jpg> -Id starry-catqueen -Name 星夜猫女王 -Desc "..." -Color #D8B4FE -Profile queen
param(
    [Parameter(Mandatory=$true)][string]$Src,
    [Parameter(Mandatory=$true)][string]$Id,
    [Parameter(Mandatory=$true)][string]$Name,
    [string]$Desc = "",
    [string]$Color = "#D8B4FE",
    [ValidateSet("queen","kitten","puppy")][string]$Profile = "queen"
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

# ---------- C# 快速抠白底助手 ----------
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

$petDir = Join-Path $env:USERPROFILE ".gemini\config\plugins\antigravity-pet\pets\$Id"
New-Item -ItemType Directory -Force -Path "$petDir\sounds" | Out-Null

# ---------- 1) 抠白底 -> idle.png（BFS 边缘连通域，保护体内白毛） ----------
$bmp = [PetImgV2]::RemoveWhiteBg($Src, 225, 24)
$idle = "$petDir\idle.png"
# 内容裁剪（找非透明包围盒）
$rect = New-Object System.Drawing.Rectangle(0,0,$bmp.Width,$bmp.Height)
$bd = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$bytes = [Math]::Abs($bd.Stride)*$bmp.Height
$rgbArr = New-Object byte[] $bytes
[System.Runtime.InteropServices.Marshal]::Copy($bd.Scan0, $rgbArr, 0, $bytes)
$minX=$bmp.Width; $minY=$bmp.Height; $maxX=-1; $maxY=-1
for($y=0;$y -lt $bmp.Height;$y++){ $row=$y*$bd.Stride; for($x=0;$x -lt $bmp.Width;$x++){ if($rgbArr[$row+$x*4+3] -gt 24){ if($x -lt $minX){$minX=$x}; if($x -gt $maxX){$maxX=$x}; if($y -lt $minY){$minY=$y}; if($y -gt $maxY){$maxY=$y} } } }
$bmp.UnlockBits($bd)
if($maxX -ge 0){ $pad=10; $minX=[Math]::Max(0,$minX-$pad); $minY=[Math]::Max(0,$minY-$pad); $maxX=[Math]::Min($bmp.Width-1,$maxX+$pad); $maxY=[Math]::Min($bmp.Height-1,$maxY+$pad); $crop=New-Object System.Drawing.Rectangle($minX,$minY,($maxX-$minX+1),($maxY-$minY+1)); $bmp2=$bmp.Clone($crop,[System.Drawing.Imaging.PixelFormat]::Format32bppArgb); $bmp.Dispose(); $bmp=$bmp2 }
$bmp.Save($idle, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Output "idle.png saved: $idle"

# ---------- 2) 8x11 雪碧图 1536x2288 ----------
$CW = 192; $CH = 208; $COLS = 8; $ROWS = 11
$img = [System.Drawing.Bitmap]::FromFile($idle)
$sheet = New-Object System.Drawing.Bitmap(($CW*$COLS),($CH*$ROWS),[System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($sheet)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality

function DrawFrame([int]$col,[int]$row,[bool]$flipX,[double]$angleDeg,[double]$scaleX,[double]$scaleY,[int]$offX,[int]$offY){
    $g=$script:g; $img=$script:img
    $cellX=$col*$script:CW; $cellY=$row*$script:CH
    $baseH=[int]($script:CH*0.78); $baseW=[int]($baseH*$img.Width/$img.Height)
    if($baseW -gt [int]($script:CW*0.85)){ $baseW=[int]($script:CW*0.85); $baseH=[int]($baseW*$img.Height/$img.Width) }
    $dw=[int]($baseW*$scaleX); $dh=[int]($baseH*$scaleY)
    $dx=$cellX+[int](($script:CW-$dw)/2)+$offX
    $dy=$cellY+($script:CH-$dh)-4+$offY
    $state=$g.Save()
    $g.SetClip((New-Object System.Drawing.Rectangle($cellX,$cellY,$script:CW,$script:CH)))
    $pivotX=$cellX+($script:CW/2)+$offX; $pivotY=$cellY+$script:CH-4+$offY
    $g.TranslateTransform($pivotX,$pivotY)
    if($angleDeg -ne 0){ $g.RotateTransform([float]$angleDeg) }
    $g.TranslateTransform(-$pivotX,-$pivotY)
    if($flipX){
        $g.TranslateTransform($cellX+($script:CW/2)+$offX,0)
        $g.ScaleTransform(-1,1)
        $g.TranslateTransform(-($cellX+($script:CW/2)+$offX),0)
    }
    $g.DrawImage($img,$dx,$dy,$dw,$dh)
    $g.Restore($state)
}

# Row 0 idle 呼吸 (6 帧)
$breath=@(0.0,1.5,3.0,1.5,0.0,-1.0)
for($f=0;$f -lt 6;$f++){ $nod=if($f -eq 4){3}else{0}; DrawFrame $f 0 $false 0 1.0 (1.0+$breath[$f]/100.0) 0 $nod }
# Row 1 running-right (8 帧)
$bobs=@(0,-5,-9,-11,-8,-4,-1,0); $tilts=@(4,-2,-5,2,5,-2,-4,2)
for($f=0;$f -lt 8;$f++){ $isHigh=$bobs[$f] -lt -8; $sq=1.0; $sx=1.0; if($isHigh){$sq=1.03;$sx=0.98}else{$sq=0.99;$sx=1.01}; DrawFrame $f 1 $false $tilts[$f] $sx $sq 0 $bobs[$f] }
# Row 2 running-left (8 帧, 翻转)
for($f=0;$f -lt 8;$f++){ $isHigh=$bobs[$f] -lt -8; $sq=1.0; $sx=1.0; if($isHigh){$sq=1.03;$sx=0.98}else{$sq=0.99;$sx=1.01}; DrawFrame $f 2 $true $tilts[$f] $sx $sq 0 $bobs[$f] }
# Row 3 waving (4 帧)
$sway=@(-8,0,8,0)
for($f=0;$f -lt 4;$f++){ DrawFrame $f 3 $false $sway[$f] 1.02 (1.0+[math]::Abs($sway[$f])/300.0) 0 0 }
# Row 4 jumping (5 帧)
$jumpY=@(3,-18,-28,-10,2); $jumpS=@(@(1.06,0.90),@(0.96,1.08),@(0.94,1.10),@(1.04,0.96),@(1.03,0.94))
for($f=0;$f -lt 5;$f++){ DrawFrame $f 4 $false 0 $jumpS[$f][0] $jumpS[$f][1] 0 $jumpY[$f] }
# Row 5 failed 晕眩 (8 帧)
for($f=0;$f -lt 8;$f++){ $ang=10*[math]::Sin($f*[math]::PI/4); $ox=[int](4*[math]::Sin($f*[math]::PI/4)); DrawFrame $f 5 $false $ang 1.0 (1.0-[math]::Abs([math]::Sin($f*[math]::PI/4))*0.03) $ox 0 }
# Row 6 waiting 歪头 (6 帧)
$waitT=@(0,3,6,6,3,0)
for($f=0;$f -lt 6;$f++){ DrawFrame $f 6 $false $waitT[$f] 1.0 1.0 0 ([int]($waitT[$f]/3)) }
# Row 7 working 敲键盘 (6 帧)
$workB=@(0,-4,-7,-5,-8,-3)
$kbPen=New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(180,167,139,250)),1.5
for($f=0;$f -lt 6;$f++){
    DrawFrame $f 7 $false (2*[math]::Sin($f*[math]::PI/3)) 1.01 (1.0-$workB[$f]/200.0) 0 $workB[$f]
    $kx=$f*$CW+36; $ky=$CH-44+$workB[$f]
    $g.DrawRectangle($kbPen,$kx,$ky,120,34)
    $row2Pen=New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(140,196,181,253)),1
    for($r2=0;$r2 -lt 3;$r2++){ $g.DrawLine($row2Pen,($kx+6),($ky+7+$r2*10),($kx+114),($ky+7+$r2*10)) }
    $row2Pen.Dispose()
    $sparkColors=@([System.Drawing.Color]::FromArgb(235,253,230,138),[System.Drawing.Color]::FromArgb(235,165,243,252))
    for($s2=0;$s2 -lt 3;$s2++){
        $sx=$kx+22+$s2*40+(2*[math]::Sin(($f+$s2)*1.2))
        $sy=$ky-18-$s2*10-(3*[math]::Abs([math]::Sin($f*1.5+$s2)))
        $brush=New-Object System.Drawing.SolidBrush ($sparkColors[($f+$s2)%2])
        $g.FillEllipse($brush,[float]$sx,[float]$sy,6,6)
        $brush.Dispose()
    }
}
$kbPen.Dispose()
# Row 8 celebrate (6 帧) + 金星
$cel=@(0,-10,-18,-14,-6,0)
for($f=0;$f -lt 6;$f++){
    DrawFrame $f 8 $false (4*[math]::Sin($f*[math]::PI/3)) 1.0 (1.0+[math]::Abs($cel[$f])/250.0) 0 $cel[$f]
    $starBrush=New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(240,253,230,138))
    $starPen=New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(200,253,230,138)),1
    for($s3=0;$s3 -lt 5;$s3++){
        $sx=$f*$CW+30+($s3*33)+(4*[math]::Sin($s3*2.1))
        $sy=$CH-30-$s3*14-($f*6)-([int](12*[math]::Abs([math]::Sin($f+$s3))))
        if($sy -lt 12){$sy=12}
        $r3=4+($s3%2)*2
        $pts=@(
            (New-Object System.Drawing.PointF ([float]($sx+$r3*2)),([float]$sy)),
            (New-Object System.Drawing.PointF ([float]($sx+$r3*0.6)),([float]($sy+$r3*0.6))),
            (New-Object System.Drawing.PointF ([float]($sx+$r3*2)),([float]($sy+$r3*1.2))),
            (New-Object System.Drawing.PointF ([float]($sx+$r3*2.6)),([float]($sy+$r3*0.6)))
        )
        $g.FillPolygon($starBrush,[System.Drawing.PointF[]]$pts)
        $g.DrawLine($starPen,[float]($sx+$r3),[float]($sy-4),[float]($sx+3*$r3),[float]($sy-4))
        $g.DrawLine($starPen,[float]($sx+$r3*2),[float]($sy-6),[float]($sx+$r3*2),[float]($sy+2))
    }
    $starPen.Dispose(); $starBrush.Dispose()
}
# Row 9-10 look-directions (16 帧)
for($f=0;$f -lt 16;$f++){
    $row=9+[int]($f/8); $col=$f%8; $flip=$f -ge 8
    $lean=[math]::Sin(($f%8)*[math]::PI/4)*6
    DrawFrame $col $row $flip $lean 1.0 1.0 ([int]($lean*0.5)) 0
}
$g.Dispose()
$sheet.Save("$petDir\spritesheet.png",[System.Drawing.Imaging.ImageFormat]::Png)
$sheet.Dispose(); $img.Dispose()
$chk=[System.Drawing.Bitmap]::FromFile("$petDir\spritesheet.png")
Write-Output ("sheet size: {0}x{1}, corner alpha: {2}" -f $chk.Width,$chk.Height,$chk.GetPixel(0,0).A)
$nonEmpty=0; for($c=0;$c -lt 8;$c++){ if($chk.GetPixel($c*$CW+96,104).A -gt 30){$nonEmpty++} }
Write-Output ("idle row non-empty cells: " + $nonEmpty)
$chk.Dispose()

# ---------- 3) 专属音效 ----------
$rate=44100
function Write-Wav([string]$path,[double[][]]$notes){
    $totalSec=0.0
    foreach($n in $notes){ $end=$n[1]+$n[2]; if($end -gt $totalSec){$totalSec=$end} }
    $totalSec+=0.08
    $total=[int]($rate*$totalSec)
    $samples=New-Object 'double[]' $total
    foreach($n in $notes){
        $freq=$n[0]; $start=[int]($rate*$n[1]); $len=[int]($rate*$n[2]); $vol=$n[3]
        for($i=0;$i -lt $len -and ($start+$i) -lt $total;$i++){
            $t=$i/$rate
            $env=[math]::Exp(-4.2*$t)*(1-[math]::Exp(-180*$t))
            $v=[math]::Sin(2*[math]::PI*$freq*$t)*0.72+[math]::Sin(2*[math]::PI*$freq*2*$t)*0.16+[math]::Sin(2*[math]::PI*$freq*3*$t)*0.06
            $samples[$start+$i]+=$v*$env*$vol
        }
    }
    $ms=New-Object System.IO.MemoryStream
    $bw=New-Object System.IO.BinaryWriter($ms)
    $bw.Write([System.Text.Encoding]::ASCII.GetBytes("RIFF"))
    $bw.Write([UInt32](36+$total*2))
    $bw.Write([System.Text.Encoding]::ASCII.GetBytes("WAVE"))
    $bw.Write([System.Text.Encoding]::ASCII.GetBytes("fmt "))
    $bw.Write([UInt32]16); $bw.Write([UInt16]1); $bw.Write([UInt16]1)
    $bw.Write([UInt32]$rate); $bw.Write([UInt32]($rate*2)); $bw.Write([UInt16]2); $bw.Write([UInt16]16)
    $bw.Write([System.Text.Encoding]::ASCII.GetBytes("data"))
    $bw.Write([UInt32]($total*2))
    for($i=0;$i -lt $total;$i++){ $v=$samples[$i]; if($v -gt 1){$v=1}elseif($v -lt -1){$v=-1}; $bw.Write([Int16]([int]($v*32000))) }
    $bw.Flush()
    [System.IO.File]::WriteAllBytes($path,$ms.ToArray())
    $bw.Close(); $ms.Dispose()
    Write-Output ("written: "+$path+" ("+(Get-Item $path).Length+" bytes)")
}

if($Profile -eq "queen"){
    # 猫女王：沉稳低音钟琴，庄重上行
    $ready=@(@(523.25,0.00,0.55,0.55),@(659.25,0.16,0.55,0.50),@(784.0,0.32,0.55,0.50),@(1046.5,0.48,0.70,0.58))
    $ask=@(@(440.0,0.00,0.25,0.55),@(523.25,0.20,0.35,0.60))
    $blk=@(@(329.6,0.00,0.28,0.50),@(261.6,0.22,0.40,0.55))
}elseif($Profile -eq "kitten"){
    # 小猫：清脆高音铃铛
    $ready=@(@(2093.0,0.00,0.25,0.42),@(2637.0,0.07,0.25,0.38),@(3136.0,0.14,0.25,0.38),@(4186.0,0.21,0.28,0.45))
    $ask=@(@(1568.0,0.00,0.13,0.42),@(2093.0,0.10,0.20,0.48))
    $blk=@(@(1318.5,0.00,0.14,0.38),@(1046.5,0.11,0.22,0.42))
}else{
    # 小狗：活泼弹跳短音
    $ready=@(@(1046.5,0.00,0.14,0.55),@(1568.0,0.08,0.12,0.50),@(1318.5,0.16,0.12,0.50),@(1568.0,0.26,0.20,0.58))
    $ask=@(@(1318.5,0.00,0.12,0.55),@(1568.0,0.09,0.16,0.60))
    $blk=@(@(784.0,0.00,0.12,0.50),@(659.25,0.10,0.20,0.55))
}
Write-Wav "$petDir\sounds\ready.wav" $ready
Write-Wav "$petDir\sounds\needs_input.wav" $ask
Write-Wav "$petDir\sounds\blocked.wav" $blk

# ---------- 4) pet.json ----------
$pj = @{
    id = $Id
    displayName = $Name
    description = $Desc
    spriteVersionNumber = 3
    themeColor = $Color
    spritesheetPath = "spritesheet.png"
    sounds = @{ ready = "sounds/ready.wav"; needs_input = "sounds/needs_input.wav"; blocked = "sounds/blocked.wav" }
}
$pj | ConvertTo-Json -Depth 4 | Set-Content "$petDir\pet.json" -Encoding UTF8
Write-Output "pet.json saved: $petDir\pet.json"
Write-Output "DONE: $Id ($Name)"
