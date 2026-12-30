<#
  install.ps1 —— Antigravity 星夜猫娘自定义配置一键同步
  用途：新电脑 / 全新 Antigravity，克隆本仓库后运行一次，即可完整复制所有自定义配置：
    1. 自动安装缺失的依赖插件（antigravity-pet / usage，git clone）
    2. 部署魔改桌宠源码 + 预编译 exe + 4 套皮肤
    3. 安装星夜猫娘 UI 主题插件
    4. 安装 FlClash 自动选节点启动器并创建桌面快捷方式（-NoProxy 可跳过）
    5. 重新编译（-SkipCompile 可跳过，直接用仓库预编译 exe）并启动桌宠、下发默认配置
  用法：
    powershell -ExecutionPolicy Bypass -File .\install.ps1
  可选开关：
    -NoProxy          跳过启动器/快捷方式安装（不想用代理链路时）
    -SkipCompile      跳过重新编译，直接使用仓库自带的预编译 AntigravityPet.exe
    -SkipPluginInstall 跳过依赖插件自动安装（本机已手动装好时）
  相关文档：docs\vpn-setup.md（VPN/节点选择）、docs\glm-setup.md（GLM-5.3 接入）
#>
param(
    [switch]$NoProxy,
    [switch]$SkipCompile,
    [switch]$SkipPluginInstall
)

$ErrorActionPreference = 'Stop'

$Arc        = Split-Path -Parent $MyInvocation.MyCommand.Path
$HomeDir    = $env:USERPROFILE
$CfgPlugins = Join-Path $HomeDir '.gemini\config\plugins'
$Agy        = Join-Path $HomeDir '.gemini\antigravity'
$PetPlugin  = Join-Path $CfgPlugins 'antigravity-pet'
$PetApp     = Join-Path $PetPlugin 'app'
$PetPets    = Join-Path $PetPlugin 'pets'
$UsageDir   = Join-Path $CfgPlugins 'usage'
$ThemeDst   = Join-Path $CfgPlugins 'starry-catgirl-theme'

function Say($msg, $color = 'Cyan') { Write-Host $msg -ForegroundColor $color }

# ---------- 0. 预检：git 是否可用（用于自动补装依赖插件） ----------
$hasGit = $false
try { git --version *> $null; if ($LASTEXITCODE -eq 0) { $hasGit = $true } } catch {}

# ---------- 1. 自动补装缺失的依赖插件（全新 Antigravity 电脑适用） ----------
if (-not $SkipPluginInstall) {
    if (-not (Test-Path (Join-Path $PetPlugin 'plugin.json'))) {
        if ($hasGit) {
            Say '[1/6] 未检测到 antigravity-pet 插件，正在从 GitHub 克隆...'
            New-Item -ItemType Directory -Force -Path $CfgPlugins | Out-Null
            git clone --depth 1 https://github.com/Wlaeg/antigravity-pet.git $PetPlugin
            if ($LASTEXITCODE -ne 0) { Say '  ! 克隆失败，请手动安装：https://github.com/Wlaeg/antigravity-pet' 'Yellow' }
        } else {
            Say '  ! 本机无 git 且缺少 antigravity-pet 插件，请手动安装：https://github.com/Wlaeg/antigravity-pet' 'Yellow'
        }
    }
    if (-not (Test-Path (Join-Path $UsageDir 'plugin.json'))) {
        if ($hasGit) {
            Say '[1/6] 未检测到 usage 插件（桌宠「📊 用量」窗口依赖），正在从 GitHub 克隆...'
            git clone --depth 1 https://github.com/ahmetdotsh/agy-usage.git $UsageDir
            if ($LASTEXITCODE -ne 0) { Say '  ! 克隆失败，用量窗口将不可用，请手动安装：https://github.com/ahmetdotsh/agy-usage' 'Yellow' }
        } else {
            Say '  ! 本机无 git 且缺少 usage 插件（用量窗口将不可用）。手动安装：https://github.com/ahmetdotsh/agy-usage' 'Yellow'
        }
    }
}

# ---------- 2. 部署魔改桌宠与 4 套皮肤 ----------
Say '[2/6] 部署魔改桌宠与皮肤...'
if (-not (Test-Path $Arc\pet\app\AntigravityPet.cs)) { throw "仓库不完整：缺少 pet\app\AntigravityPet.cs" }
New-Item -ItemType Directory -Force -Path $PetApp, $PetPets | Out-Null
Copy-Item (Join-Path $Arc 'pet\app\AntigravityPet.cs') $PetApp -Force
Copy-Item (Join-Path $Arc 'pet\app\AntigravityPet.exe') $PetApp -Force
Copy-Item (Join-Path $Arc 'pet\pets\*') $PetPets -Recurse -Force

# ---------- 3. 安装星夜猫娘 UI 主题 ----------
Say '[3/6] 安装星夜猫娘 UI 主题...'
New-Item -ItemType Directory -Force -Path $ThemeDst | Out-Null
Copy-Item (Join-Path $Arc 'theme\starry-catgirl-theme\*') $ThemeDst -Recurse -Force

# ---------- 4. 安装 FlClash 自动选节点启动器 + 桌面快捷方式 ----------
if (-not $NoProxy) {
    Say '[4/6] 安装 FlClash 自动选节点启动器与桌面快捷方式...'
    New-Item -ItemType Directory -Force -Path $Agy | Out-Null
    Copy-Item (Join-Path $Arc 'proxy\*') $Agy -Force
    try {
        $ws      = New-Object -ComObject WScript.Shell
        $desktop = [Environment]::GetFolderPath('Desktop')
        $lnkPath = Join-Path $desktop 'Antigravity (星夜猫娘).lnk'
        $lnk = $ws.CreateShortcut($lnkPath)
        $lnk.TargetPath    = Join-Path $env:WINDIR 'System32\wscript.exe'
        $lnk.Arguments     = '"' + (Join-Path $Agy 'launch-antigravity-proxy.vbs') + '"'
        $lnk.WorkingDirectory = $Agy
        $lnk.IconLocation = (Join-Path $Agy 'starry-catgirl.ico') + ',0'
        $lnk.Save()
        Say "  + 桌面快捷方式：$lnkPath"
    } catch { Say "  ! 快捷方式创建失败：$($_.Exception.Message)" 'Yellow' }
} else {
    Say '[4/6] 已指定 -NoProxy，跳过启动器安装' 'DarkGray'
}

# ---------- 5. 重新编译并启动桌宠 ----------
Say '[5/6] 启动桌宠...'
try { Stop-Process -Name AntigravityPet -Force -ErrorAction SilentlyContinue } catch {}
Start-Sleep -Seconds 2

if (-not $SkipCompile) {
    $fw  = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
    $wpf = Join-Path $fw 'WPF'
    if (Test-Path (Join-Path $fw 'csc.exe')) {
        $outNew = Join-Path $PetApp 'AntigravityPet.new.exe'
        $cs     = Join-Path $PetApp 'AntigravityPet.cs'
        & (Join-Path $fw 'csc.exe') /nologo /target:winexe /optimize+ /utf8output /out:"$outNew" `
            /r:"$fw\System.dll" `
            /r:"$fw\System.Core.dll" `
            /r:"$fw\System.Drawing.dll" `
            /r:"$fw\System.Windows.Forms.dll" `
            /r:"$fw\System.Web.Extensions.dll" `
            /r:"$fw\System.Xaml.dll" `
            /r:"$wpf\WindowsBase.dll" `
            /r:"$wpf\PresentationCore.dll" `
            /r:"$wpf\PresentationFramework.dll" `
            "$cs"
        if ($LASTEXITCODE -eq 0 -and (Test-Path $outNew)) {
            Move-Item $outNew (Join-Path $PetApp 'AntigravityPet.exe') -Force
            Say '  + 编译成功'
        } else {
            if (Test-Path $outNew) { Remove-Item $outNew -Force }
            Say '  ! 编译失败，改用仓库预编译 exe' 'Yellow'
        }
    } else {
        Say '  ! 未找到 .NET Framework csc.exe，改用仓库预编译 exe' 'Yellow'
    }
}

$taskOk = $false
schtasks /Query /TN 'AntigravityPetLauncher' *> $null
if ($LASTEXITCODE -eq 0) {
    schtasks /Run /TN 'AntigravityPetLauncher' | Out-Null
    $taskOk = ($LASTEXITCODE -eq 0)
}
if (-not $taskOk) {
    Say '  = 无计划任务 AntigravityPetLauncher，直接启动 exe'
    Start-Process (Join-Path $PetApp 'AntigravityPet.exe')
}

# ---------- 6. 下发默认配置 ----------
Start-Sleep -Seconds 4
function Post($path, $body) {
    try { Invoke-RestMethod -Uri "http://127.0.0.1:47821$path" -Method Post -Body $body -ContentType 'application/json' -TimeoutSec 5 | Out-Null }
    catch { Say "  ! 控制接口 $path 暂不可达（桌宠可能还在启动）" 'Yellow' }
}
Post '/skin' '{"skin":"starry-catgirl"}'
Post '/control' '{"action":"autoWalk","value":"true"}'
Post '/control' '{"action":"snapToAgy","value":"false"}'
Post '/control' '{"action":"autoSwitchByModel","value":"true"}'
Post '/control' '{"action":"soundAlert","value":"true"}'
Post '/control' '{"action":"autoStartOnBoot","value":"true"}'
Post '/control' '{"action":"show"}'

Say ''
Say '同步完成！' 'Green'
Say '- 主题需手动应用一次：Antigravity 设置 → Themes → 星夜猫娘 → Apply'
Say '- 启动器用户请确认 FlClash 已安装、端口 7890 / 9090 开启（详见 docs\vpn-setup.md）'
Say '- 想接入 GLM-5.3 模型（桌宠会牵出星夜柴犬）：详见 docs\glm-setup.md'
Say '- 之后每次通过桌面快捷方式「Antigravity (星夜猫娘)」启动即可'
