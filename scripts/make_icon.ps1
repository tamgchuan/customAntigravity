# 猫娘 PNG -> 256x256 多尺寸 ICO -> 替换桌面快捷方式图标
Add-Type -AssemblyName System.Drawing

$srcPng  = Join-Path $env:USERPROFILE '.gemini\config\plugins\antigravity-pet\pets\starry-catgirl\idle.png'
$icoPath = Join-Path $env:USERPROFILE '.gemini\antigravity\starry-catgirl.ico'
$lnkPath = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Antigravity (星夜猫娘).lnk'

# 1) 生成 256x256 干净位图（保持透明）
$src = [System.Drawing.Bitmap]::FromFile($srcPng)
$bmp = New-Object System.Drawing.Bitmap(256, 256, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
# 等比缩放居中
$scale = [math]::Min(256 / $src.Width, 256 / $src.Height)
$dw = [int]($src.Width * $scale); $dh = [int]($src.Height * $scale)
$g.DrawImage($src, [int]((256 - $dw) / 2), [int]((256 - $dh) / 2), $dw, $dh)
$g.Dispose(); $src.Dispose()

# 2) PNG 编码为字节
$ms = New-Object System.IO.MemoryStream
$bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
$pngBytes = $ms.ToArray()
$bmp.Dispose(); $ms.Dispose()

# 3) 拼合法 ICO（多尺寸：256 PNG + 48/32/16 PNG）
$sizes = @(256, 48, 32, 16)
$images = @()
foreach ($s in $sizes) {
    $src2 = [System.Drawing.Bitmap]::FromFile($srcPng)
    $b = New-Object System.Drawing.Bitmap($s, $s, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $gg = [System.Drawing.Graphics]::FromImage($b)
    $gg.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $gg.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $sc = [math]::Min($s / $src2.Width, $s / $src2.Height)
    $w2 = [int]($src2.Width * $sc); $h2 = [int]($src2.Height * $sc)
    $gg.DrawImage($src2, [int](($s - $w2) / 2), [int](($s - $h2) / 2), $w2, $h2)
    $gg.Dispose(); $src2.Dispose()
    $m2 = New-Object System.IO.MemoryStream
    $b.Save($m2, [System.Drawing.Imaging.ImageFormat]::Png)
    $images += ,(@($s, $m2.ToArray()))
    $b.Dispose(); $m2.Dispose()
}

$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($fs)
# ICONDIR: reserved=0, type=1(icon), count=N
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$images.Count)
# ICONDIRENTRY 头部长度 = 6 + 16*N
$offset = 6 + 16 * $images.Count
foreach ($pair in $images) {
    $s = $pair[0]; $data = $pair[1]
    $wByte = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([Byte]$wByte)          # width
    $bw.Write([Byte]$wByte)          # height
    $bw.Write([Byte]0)               # palette
    $bw.Write([Byte]0)               # reserved
    $bw.Write([UInt16]1)             # color planes
    $bw.Write([UInt16]32)            # bpp
    $bw.Write([UInt32]$data.Length)  # size
    $bw.Write([UInt32]$offset)       # offset
    $offset += $data.Length
}
foreach ($pair in $images) { $bw.Write($pair[1]) }
$bw.Flush(); $bw.Close(); $fs.Dispose()
Write-Output ("ico written: {0} bytes" -f (Get-Item $icoPath).Length)

# 4) 替换快捷方式图标
$sh = New-Object -ComObject WScript.Shell
$lnk = $sh.CreateShortcut($lnkPath)
$lnk.IconLocation = "$icoPath,0"
$lnk.Save()
Write-Output ("lnk icon -> " + $lnk.IconLocation)

# 5) 刷新图标缓存
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class IconRefresh {
    [DllImport("shell32.dll")]
    public static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);
}
"@
[IconRefresh]::SHChangeNotify(0x08000000, 0x0000, [IntPtr]::Zero, [IntPtr]::Zero)
Write-Output "icon cache refreshed"

# 6) 清理测试计划任务
schtasks /Delete /TN "TestCatgirlSplash" /F 2>$null | Out-Null
Write-Output "done"
