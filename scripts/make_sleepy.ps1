# 星夜猫娘·深夜版：夜色滤镜雪碧图 + 音效复制
Add-Type -AssemblyName System.Drawing
$srcDir = Join-Path $env:USERPROFILE '.gemini\config\plugins\antigravity-pet\pets\starry-catgirl'
$dstDir = Join-Path $env:USERPROFILE '.gemini\config\plugins\antigravity-pet\pets\starry-catgirl-sleepy'
New-Item -ItemType Directory -Force -Path $dstDir | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $dstDir "sounds") | Out-Null

# 夜色滤镜：压暗偏蓝紫，保留透明通道
$src = [System.Drawing.Bitmap]::FromFile((Join-Path $srcDir "spritesheet.png"))
$bmp = New-Object System.Drawing.Bitmap($src.Width, $src.Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$cm = New-Object System.Drawing.Imaging.ColorMatrix
$cm.Matrix00 = 0.72; $cm.Matrix11 = 0.70; $cm.Matrix22 = 1.08
$cm.Matrix40 = -0.02; $cm.Matrix41 = -0.02; $cm.Matrix42 = 0.06
$ia = New-Object System.Drawing.Imaging.ImageAttributes
$ia.SetColorMatrix($cm)
$destRect = New-Object System.Drawing.Rectangle(0, 0, $src.Width, $src.Height)
$g.DrawImage($src, $destRect, 0, 0, $src.Width, $src.Height, [System.Drawing.GraphicsUnit]::Pixel, $ia)
$g.Dispose()
$bmp.Save((Join-Path $dstDir "spritesheet.png"), [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose(); $src.Dispose()

# 复制音效
Copy-Item -Path (Join-Path $srcDir "sounds\*.wav") -Destination (Join-Path $dstDir "sounds") -Force

# 校验
$chk = [System.Drawing.Bitmap]::FromFile((Join-Path $dstDir "spritesheet.png"))
Write-Output ("sleepy size: {0}x{1}" -f $chk.Width, $chk.Height)
$px = $chk.GetPixel(0, 0)
Write-Output ("sleepy corner alpha: " + $px.A)
$chk.Dispose()
Get-ChildItem $dstDir | ForEach-Object { Write-Output ("file: " + $_.Name) }
