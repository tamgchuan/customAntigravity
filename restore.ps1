# 星夜猫娘自定义配置一键恢复
# 用途：Antigravity / antigravity-pet 插件更新后，恢复全部自定义设置
# 用法：右键"使用 PowerShell 运行"，或在 PowerShell 中执行：powershell -ExecutionPolicy Bypass -File restore.ps1
$ErrorActionPreference = "Stop"

$Arc  = Split-Path -Parent $MyInvocation.MyCommand.Path
$CfgPlugins = "C:\Users\EDY\.gemini\config\plugins"
$Agy  = "C:\Users\EDY\.gemini\antigravity"
$PetPlugin = Join-Path $CfgPlugins "antigravity-pet"
$PetApp = Join-Path $PetPlugin "app"

Write-Host "[1/5] 恢复宠物插件（源码+皮肤+音效）..." -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path "$PetApp","$PetPlugin\pets" | Out-Null
Copy-Item (Join-Path $Arc "pet\app\AntigravityPet.cs") $PetApp -Force
Copy-Item (Join-Path $Arc "pet\app\AntigravityPet.exe") $PetApp -Force
Copy-Item (Join-Path $Arc "pet\pets\*") (Join-Path $PetPlugin "pets") -Recurse -Force

Write-Host "[2/5] 恢复启动脚本（猫娘弹窗+代理）..." -ForegroundColor Cyan
Copy-Item (Join-Path $Arc "proxy\ensure-flclash-gemini.ps1") $Agy -Force
Copy-Item (Join-Path $Arc "proxy\launch-antigravity-proxy.vbs") $Agy -Force
Copy-Item (Join-Path $Arc "proxy\starry-catgirl.ico") $Agy -Force

Write-Host "[3/7] 恢复星夜猫娘主题插件..." -ForegroundColor Cyan
$ThemeDst = Join-Path $CfgPlugins "starry-catgirl-theme"
New-Item -ItemType Directory -Force -Path $ThemeDst | Out-Null
Copy-Item (Join-Path $Arc "theme\starry-catgirl-theme\*") $ThemeDst -Recurse -Force

Write-Host "[4/7] 恢复 qoder-bridge 规则桥接插件..." -ForegroundColor Cyan
$BridgeDst = Join-Path $CfgPlugins "qoder-bridge"
New-Item -ItemType Directory -Force -Path "$BridgeDst\rules" | Out-Null
Copy-Item (Join-Path $Arc "plugins\qoder-bridge\plugin.json") $BridgeDst -Force
Copy-Item (Join-Path $Arc "plugins\qoder-bridge\rules\*") (Join-Path $BridgeDst "rules") -Force

Write-Host "[5/7] 恢复全局记忆（仅目标不存在时，不覆盖新记忆）..." -ForegroundColor Cyan
$MemDst = "C:\Users\EDY\.qoder-cn\memory"
New-Item -ItemType Directory -Force -Path $MemDst | Out-Null
Get-ChildItem (Join-Path $Arc "memory") -File | ForEach-Object {
    $dst = Join-Path $MemDst $_.Name
    if (-not (Test-Path $dst)) {
        Copy-Item $_.FullName $dst -Force
        Write-Host ("  + 恢复缺失记忆卡：" + $_.Name)
    } else {
        Write-Host ("  = 已存在保留新记忆：" + $_.Name) -ForegroundColor DarkGray
    }
}

Write-Host "[6/7] 重新编译宠物 exe..." -ForegroundColor Cyan
try { Stop-Process -Name AntigravityPet -Force -ErrorAction SilentlyContinue } catch {}
Start-Sleep -Seconds 2
$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
if (-not (Test-Path "$fw\csc.exe")) { throw "未找到 csc.exe: $fw" }
& "$fw\csc.exe" /nologo /target:winexe /optimize+ /utf8output /out:"$PetApp\AntigravityPet.exe" `
    /r:"$fw\System.dll" /r:"$fw\System.Core.dll" /r:"$fw\System.Drawing.dll" `
    /r:"$fw\System.Windows.Forms.dll" /r:"$fw\System.Web.Extensions.dll" /r:"$fw\System.Xaml.dll" `
    /r:"$wpf\WindowsBase.dll" /r:"$wpf\PresentationCore.dll" /r:"$wpf\PresentationFramework.dll" `
    "$PetApp\AntigravityPet.cs"
if ($LASTEXITCODE -ne 0) { throw "编译失败: $LASTEXITCODE" }

Write-Host "[7/7] 重启桌宠并下发默认配置..." -ForegroundColor Cyan
schtasks /Run /TN "AntigravityPetLauncher" | Out-Null
Start-Sleep -Seconds 4
function Post($path, $body) {
    try { Invoke-RestMethod -Uri "http://127.0.0.1:47821$path" -Method Post -Body $body -ContentType "application/json" -TimeoutSec 5 | Out-Null } catch { Write-Host ("  ! " + $path + " 失败: " + $_.Exception.Message) -ForegroundColor Yellow }
}
Post "/control" '{"action":"quit","restart":true}'
Start-Sleep -Milliseconds 500
Post "/skin" '{"skin":"starry-catgirl"}'
Post "/control" '{"action":"autoWalk","value":"true"}'
Post "/control" '{"action":"snapToAgy","value":"false"}'
Post "/control" '{"action":"autoSwitchByModel","value":"true"}'
Post "/control" '{"action":"soundAlert","value":"true"}'
Post "/control" '{"action":"autoStartOnBoot","value":"true"}'
Post "/control" '{"action":"show"}'

Write-Host ""
Write-Host "恢复完成。" -ForegroundColor Green
Write-Host "· 桌宠已用星夜猫娘皮肤运行（窗口跟随开启、不乱跑、星光提示音、开机自启）" -ForegroundColor Gray
Write-Host "· 主题需手动应用一次：Antigravity 设置 → Themes → 星夜猫娘 → Apply" -ForegroundColor Gray
Write-Host "· 桌面快捷方式图标若被更新重置，右键快捷方式 → 属性 → 更改图标 → 选 C:\Users\EDY\.gemini\antigravity\starry-catgirl.ico" -ForegroundColor Gray
