<#
  ensure-flclash-gemini.ps1
  Startup mode (default):
    1. Ensure FlClash is running and 127.0.0.1:7890 is listening.
    2. Query Clash/Mihomo External Controller (127.0.0.1:9090) for proxy latency.
    3. Demote likely-blocked regions (HK/MO/RU/etc.), sort by ping ascending,
       switch to each, and stop at the first node passing geo + Gemini + Cloud Code checks.
  Watch mode (-Watch):
    Lightweight monitor tied to Antigravity process lifetime. Checks current node
    latency every 60s (no node switching unless unhealthy). If initial ping >1200ms
    or times out, runs a 10s continuous burst ping check; if >80% samples are bad
    (>1200ms or timeout), re-selects a verified Gemini-capable node faster by at least
    MinImproveMs (300ms; or any working node if >=50% timed out), without restarting
    Antigravity. Auto-exits within 5s after Antigravity closes.
  Exit code: 0 = ok/proceed, 1 = abort launch.
#>

param(
    [switch]$DryRun,
    [switch]$Watch,
    [switch]$NoUi,
    [switch]$ForceScan,
    [int]$WatchIntervalSec = 60,
    [int]$BurstWindowSec = 10,
    [double]$BurstBadRatio = 0.80,
    [int]$BurstPingTimeoutMs = 3500,
    [int]$HighDelayMs = 1200,
    [int]$MinImproveMs = 300,
    [int]$WatchCooldownSec = 180,
    [int]$WatchIdleGraceSec = 20,
    [string]$TargetProcessName = 'Antigravity'
)

$ErrorActionPreference = 'Stop'

# Ensure local controller REST API calls never inherit HTTP_PROXY / HTTPS_PROXY
[System.Net.WebRequest]::DefaultWebProxy = [System.Net.GlobalProxySelection]::GetEmptyWebProxy()
Remove-Item Env:HTTP_PROXY  -ErrorAction SilentlyContinue
Remove-Item Env:HTTPS_PROXY -ErrorAction SilentlyContinue
Remove-Item Env:http_proxy  -ErrorAction SilentlyContinue
Remove-Item Env:https_proxy -ErrorAction SilentlyContinue

$ProxyHost     = '127.0.0.1'
$ProxyPort     = 7890
$ProxyUrl      = "http://$ProxyHost`:$ProxyPort"
$ControllerUrl = 'http://127.0.0.1:9090'
$FlClashExe    = 'C:\Program Files\FlClash\FlClash.exe'
$ClashCfgPath     = Join-Path $env:APPDATA 'com.follow\clash\config.yaml'
$ClashProfilesDir = Join-Path $env:APPDATA 'com.follow\clash\profiles'
$ClashPrefsPath   = Join-Path $env:APPDATA 'com.follow\clash\shared_preferences.json'
$ClashPrefsBackup = Join-Path $env:USERPROFILE '.gemini\antigravity\flclash-prefs.bak'
$ProfileFailoverCooldownSec = 300
$script:LastProfileFailoverTime = [datetime]::MinValue
$LogFile       = Join-Path $env:USERPROFILE '.gemini\antigravity\flclash-gemini.log'
$PidFile       = Join-Path $env:USERPROFILE '.gemini\antigravity\flclash-gemini-watch.pid'
$BlacklistFile = Join-Path $env:USERPROFILE '.gemini\antigravity\flclash-gemini-blacklist.json'
$LsLogFile     = Join-Path $env:APPDATA 'Antigravity\logs\language_server.log'
$WatchTickSec  = 5
$LocationBlockBlacklistMin   = 1440
$NetErrorBlacklistMin        = 10
$FlClashAutoStartCooldownSec = 30
$LogSwitchCooldownSec        = 15
$PostSwitchLogGraceSec       = 20
$DelayTestUrl  = 'https://www.gstatic.com/generate_204'
$DelayTimeout  = 5000
$MaxCandidates = 20
$WaitPortSec   = 25
$BlockedLocs   = @('CN', 'HK', 'MO', 'RU', 'BY', 'IR', 'KP', 'SY', 'CU')
$MetaTypes     = @('Direct', 'Reject', 'RejectDrop', 'Compatible', 'Pass', 'Selector', 'URLTest', 'Fallback', 'LoadBalance', 'Relay')

# Info/banner proxy name keywords (ASCII \uXXXX escapes for PS 5.1 encoding safety)
$SkipNamePattern   = 'DIRECT|REJECT|PASS|\u5269\u4f59\u6d41\u91cf|\u8fc7\u671f|\u5230\u671f|\u5b98\u7f51|\u91cd\u7f6e|\u5957\u9910|\u9080\u8bf7|\u516c\u544a|\u8ba2\u9605|\u6d41\u91cf'
# Demote (not delete) names hinting blocked Gemini regions so JP/SG/US/TW are tried first
$DemoteNamePattern = '\u9999\u6e2f|HK|Hong\s*Kong|\u6fb3\u95e8|MO|Macau|\u4fc4\u7f57\u65af|RU|Russia|\u767d\u4fc4|\u4f0a\u6717'
# Prefer AI-optimized or residential/main nodes when latency is acceptable
$PreferNamePattern   = 'HY2|Reality|\u5bb6\u5bbd|\u539f\u751f|\u4f4f\u5b85|\u4e3b\u529b|Gemini'
$PreferMaxDelayMs    = 600

function Write-Log([string]$Msg) {
    $line = ('[{0}] {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Msg)
    try {
        if (Test-Path -LiteralPath $LogFile) {
            $fi = Get-Item -LiteralPath $LogFile -ErrorAction SilentlyContinue
            if ($fi -and $fi.Length -gt 524288) {
                $tail = Get-Content -LiteralPath $LogFile -Tail 200 -Encoding UTF8 -ErrorAction SilentlyContinue
                [System.IO.File]::WriteAllLines($LogFile, [string[]]$tail, [System.Text.Encoding]::UTF8)
            }
        }
        Add-Content -LiteralPath $LogFile -Value $line -Encoding UTF8
    } catch {}
    if ($DryRun) { Write-Output $line }
}

function U([string]$Escaped) {
    return [regex]::Unescape($Escaped)
}

$script:UiState    = $null
$script:UiRunspace = $null
$script:UiPs       = $null
$script:UiHandle   = $null

function Start-StartupUi {
    if ($Watch -or $DryRun -or $NoUi) { return }
    try {
        $script:UiState = [hashtable]::Synchronized(@{
            Status    = (U '\u6b63\u5728\u68c0\u67e5\u4ee3\u7406\u670d\u52a1...')
            SubText   = (U 'Antigravity \u542f\u52a8\u4e2d')
            Title     = (U 'Antigravity \u542f\u52a8\u4e2d')
            CancelTxt = (U '\u53d6\u6d88')
            Close     = $false
            Cancelled = $false
        })

        $rs = [runspacefactory]::CreateRunspace()
        $rs.ApartmentState = 'STA'
        $rs.ThreadOptions  = 'ReuseThread'
        $rs.Open()
        $rs.SessionStateProxy.SetVariable('ui', $script:UiState)

        $ps = [powershell]::Create()
        $ps.Runspace = $rs
        [void]$ps.AddScript({
            Add-Type -AssemblyName PresentationFramework
            Add-Type -AssemblyName PresentationCore
            Add-Type -AssemblyName WindowsBase

            $imgPath = Join-Path $env:USERPROFILE '.gemini\config\plugins\antigravity-pet\pets\starry-catgirl\idle.png'

            $win = New-Object System.Windows.Window
            $win.Width = 320
            $win.Height = 340
            $win.AllowsTransparency = $true
            $win.WindowStyle = [System.Windows.WindowStyle]::None
            $win.Background = [System.Windows.Media.Brushes]::Transparent
            $win.Topmost = $true
            $win.ShowInTaskbar = $true
            $win.ResizeMode = [System.Windows.ResizeMode]::NoResize
            $win.WindowStartupLocation = [System.Windows.WindowStartupLocation]::CenterScreen

            $root = New-Object System.Windows.Controls.StackPanel
            $root.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
            $root.HorizontalAlignment = [System.Windows.HorizontalAlignment]::Center

            $card = New-Object System.Windows.Controls.Border
            $card.Background = (New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.Color]::FromArgb(235, 26, 24, 48)))
            $card.BorderBrush = (New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.Color]::FromArgb(255, 139, 92, 246)))
            $card.BorderThickness = New-Object System.Windows.Thickness 1.5
            $card.CornerRadius = New-Object System.Windows.CornerRadius 14
            $card.Padding = New-Object System.Windows.Thickness 14,10,14,10
            $card.Width = 300
            $shadow = New-Object System.Windows.Media.Effects.DropShadowEffect
            $shadow.Color = [System.Windows.Media.Color]::FromArgb(160, 139, 92, 246)
            $shadow.BlurRadius = 14
            $shadow.ShadowDepth = 0
            $card.Effect = $shadow

            $cardPanel = New-Object System.Windows.Controls.StackPanel

            $titleRow = New-Object System.Windows.Controls.DockPanel
            $lblStatus = New-Object System.Windows.Controls.TextBlock
            $lblStatus.FontFamily = New-Object System.Windows.Media.FontFamily 'Microsoft YaHei UI'
            $lblStatus.FontSize = 13
            $lblStatus.FontWeight = [System.Windows.FontWeights]::Bold
            $lblStatus.Foreground = [System.Windows.Media.Brushes]::White
            $lblStatus.Text = [string]$ui.Status
            $lblStatus.TextTrimming = [System.Windows.TextTrimming]::CharacterEllipsis

            $btnCancel = New-Object System.Windows.Controls.Button
            $btnCancel.Content = [string]$ui.CancelTxt
            $btnCancel.FontFamily = New-Object System.Windows.Media.FontFamily 'Microsoft YaHei UI'
            $btnCancel.FontSize = 11
            $btnCancel.Foreground = (New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.Color]::FromArgb(255, 196, 181, 253)))
            $btnCancel.Background = [System.Windows.Media.Brushes]::Transparent
            $btnCancel.BorderBrush = (New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.Color]::FromArgb(120, 139, 92, 246)))
            $btnCancel.BorderThickness = New-Object System.Windows.Thickness 1
            $btnCancel.Padding = New-Object System.Windows.Thickness 8,3,8,3
            $btnCancel.Cursor = [System.Windows.Input.Cursors]::Hand
            [void]$btnCancel.Add_Click({
                $ui.Cancelled = $true
                $btnCancel.IsEnabled = $false
                $win.Close()
            })
            [void]$titleRow.Children.Add($btnCancel)
            [void]$titleRow.SetDock($btnCancel, [System.Windows.Controls.Dock]::Right)
            [void]$titleRow.Children.Add($lblStatus)
            [void]$titleRow.SetDock($lblStatus, [System.Windows.Controls.Dock]::Left)
            [void]$cardPanel.Children.Add($titleRow)

            $lblSub = New-Object System.Windows.Controls.TextBlock
            $lblSub.FontFamily = New-Object System.Windows.Media.FontFamily 'Microsoft YaHei UI'
            $lblSub.FontSize = 11
            $lblSub.Foreground = (New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.Color]::FromArgb(255, 196, 181, 253)))
            $lblSub.Text = [string]$ui.SubText
            $lblSub.TextTrimming = [System.Windows.TextTrimming]::CharacterEllipsis
            $lblSub.Margin = New-Object System.Windows.Thickness 0,4,0,0
            [void]$cardPanel.Children.Add($lblSub)

            $bar = New-Object System.Windows.Controls.ProgressBar
            $bar.Height = 4
            $bar.IsIndeterminate = $true
            $bar.Foreground = (New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.Color]::FromArgb(255, 167, 139, 250)))
            $bar.Background = (New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.Color]::FromArgb(51, 255, 255, 255)))
            $bar.BorderThickness = New-Object System.Windows.Thickness 0
            $bar.Margin = New-Object System.Windows.Thickness 0,10,0,0
            [void]$cardPanel.Children.Add($bar)

            $card.Child = $cardPanel
            [void]$root.Children.Add($card)

            $pet = New-Object System.Windows.Controls.Image
            $pet.Height = 180
            $pet.Stretch = [System.Windows.Media.Stretch]::Uniform
            $pet.Margin = New-Object System.Windows.Thickness 0,8,0,0
            if (Test-Path $imgPath) {
                $bmp = New-Object System.Windows.Media.Imaging.BitmapImage
                $bmp.BeginInit()
                $bmp.UriSource = New-Object System.Uri($imgPath)
                $bmp.CacheOption = [System.Windows.Media.Imaging.BitmapCacheOption]::OnLoad
                $bmp.EndInit()
                $bmp.Freeze()
                $pet.Source = $bmp
            }
            $tt = New-Object System.Windows.Media.TranslateTransform
            $pet.RenderTransform = $tt
            [void]$root.Children.Add($pet)

            $win.Content = $root

            [void]$win.Add_MouseLeftButtonDown({
                try { $win.DragMove() } catch {}
            })
            [void]$win.Add_Closing({
                if (-not $ui.Close) { $ui.Cancelled = $true }
            })

            $phase = 0.0
            $timer = New-Object System.Windows.Threading.DispatcherTimer
            $timer.Interval = [TimeSpan]::FromMilliseconds(40)
            $timer.Add_Tick({
                if ($ui.Close) {
                    $timer.Stop()
                    $win.Close()
                    return
                }
                $script:phase += 0.18
                $tt.Y = -[Math]::Abs([Math]::Sin($script:phase)) * 10
                if ($lblStatus.Text -ne [string]$ui.Status) { $lblStatus.Text = [string]$ui.Status }
                if ($lblSub.Text -ne [string]$ui.SubText) { $lblSub.Text = [string]$ui.SubText }
            })
            $timer.Start()

            [void]$win.ShowDialog()
            $timer.Stop()
        })

        $script:UiRunspace = $rs
        $script:UiPs       = $ps
        $script:UiHandle   = $ps.BeginInvoke()
    } catch {
        Write-Log "Startup UI failed to initialize: $($_.Exception.Message)"
        $script:UiState    = $null
        $script:UiRunspace = $null
        $script:UiPs       = $null
        $script:UiHandle   = $null
    }
}

function Set-StartupUiStatus([string]$Status, [string]$SubText = '') {
    if ($null -ne $script:UiState) {
        $script:UiState.Status  = $Status
        $script:UiState.SubText = $SubText
    }
}

function Test-StartupUiCancelled {
    if ($null -ne $script:UiState -and $script:UiState.Cancelled) {
        return $true
    }
    return $false
}

function Stop-StartupUi {
    if ($null -ne $script:UiState) {
        $script:UiState.Close = $true
    }
    if ($null -ne $script:UiHandle) {
        try {
            $null = $script:UiHandle.AsyncWaitHandle.WaitOne(1500, $false)
            if ($script:UiHandle.IsCompleted -and $null -ne $script:UiPs) {
                $script:UiPs.EndInvoke($script:UiHandle) | Out-Null
            }
        } catch {}
        $script:UiHandle = $null
    }
    if ($null -ne $script:UiPs) {
        try { $script:UiPs.Dispose() } catch {}
        $script:UiPs = $null
    }
    if ($null -ne $script:UiRunspace) {
        try { $script:UiRunspace.Close(); $script:UiRunspace.Dispose() } catch {}
        $script:UiRunspace = $null
    }
    $script:UiState = $null
}

function Show-Popup([string]$Msg, [string]$Title = 'Antigravity withProxy', [string]$Buttons = 'OK', [string]$Icon = 'Information') {
    Stop-StartupUi
    if ($DryRun) {
        Write-Log "POPUP [$Title]: $Msg"
        return 'Yes'
    }
    Add-Type -AssemblyName System.Windows.Forms
    $btn = [System.Windows.Forms.MessageBoxButtons]::$Buttons
    $ico = [System.Windows.Forms.MessageBoxIcon]::$Icon
    return [System.Windows.Forms.MessageBox]::Show($Msg, $Title, $btn, $ico).ToString()
}

function Test-TcpPort([string]$TargetHost, [int]$Port, [int]$TimeoutMs = 400) {
    $client = New-Object System.Net.Sockets.TcpClient
    try {
        $iar = $client.BeginConnect($TargetHost, $Port, $null, $null)
        if (-not $iar.AsyncWaitHandle.WaitOne($TimeoutMs, $false)) { return $false }
        $client.EndConnect($iar)
        return $true
    } catch {
        return $false
    } finally {
        $client.Close()
    }
}

function Get-ControllerHeaders {
    $headers = @{}
    if (Test-Path -LiteralPath $ClashCfgPath) {
        $lines = [System.IO.File]::ReadAllLines($ClashCfgPath, [System.Text.Encoding]::UTF8)
        foreach ($line in $lines) {
            if ($line -match '^secret:\s*(.+)$') {
                $s = $matches[1].Trim().Trim('"').Trim("'")
                if ($s.Length -gt 0) {
                    $headers['Authorization'] = "Bearer $s"
                }
                break
            }
        }
    }
    return $headers
}

function Invoke-ClashApi([string]$Method, [string]$Path, $BodyObj = $null, [int]$TimeoutSec = 5) {
    $headers = Get-ControllerHeaders
    $uri = "$ControllerUrl$Path"
    $params = @{
        Method      = $Method
        Uri         = $uri
        Headers     = $headers
        TimeoutSec  = $TimeoutSec
        ErrorAction = 'Stop'
    }
    if ($null -ne $BodyObj) {
        $json = $BodyObj | ConvertTo-Json -Compress
        $params['ContentType'] = 'application/json; charset=utf-8'
        $params['Body'] = [System.Text.Encoding]::UTF8.GetBytes($json)
    }
    $resp = Invoke-WebRequest @params -UseBasicParsing
    if ($resp.RawContentStream -and $resp.RawContentStream.Length -gt 0) {
        $resp.RawContentStream.Position = 0
        $sr = New-Object System.IO.StreamReader($resp.RawContentStream, [System.Text.Encoding]::UTF8)
        $utf8Text = $sr.ReadToEnd()
        $sr.Close()
        if ($utf8Text.Length -gt 0) {
            return ($utf8Text | ConvertFrom-Json)
        }
    }
    return $null
}

function Get-GroupRealCandidates($Proxies, [string]$GroupName) {
    if (-not $Proxies -or -not $GroupName -or -not $Proxies.PSObject.Properties[$GroupName]) {
        return @()
    }
    $grp = $Proxies.$GroupName
    if (-not $grp -or -not $grp.all) {
        return @()
    }
    $result = @()
    foreach ($name in @($grp.all)) {
        if (-not $Proxies.PSObject.Properties[$name]) { continue }
        $pObj = $Proxies.$name
        if ($MetaTypes -contains [string]$pObj.type) { continue }
        if ($name -match $SkipNamePattern) { continue }
        $result += [string]$name
    }
    return $result
}

function Get-TargetGroupAndProxies {
    $configs = Invoke-ClashApi -Method 'GET' -Path '/configs' -TimeoutSec 5
    $mode = if ($configs -and $configs.mode) { [string]$configs.mode } else { 'global' }
    if ($mode -ine 'global') {
        try {
            Invoke-ClashApi -Method 'PATCH' -Path '/configs' -BodyObj @{ mode = 'global' } -TimeoutSec 5 | Out-Null
            Write-Log "Enforced global mode (was '$mode')."
            $mode = 'global'
        } catch {
            Write-Log "Failed to enforce global mode (was '$mode'): $($_.Exception.Message)"
        }
    }

    $allProxiesResp = Invoke-ClashApi -Method 'GET' -Path '/proxies' -TimeoutSec 5
    $proxies = $allProxiesResp.proxies

    $targetGroup = $null
    $candidates = @()
    $currentNode = ''

    if ($proxies.PSObject.Properties['GLOBAL'] -and $proxies.GLOBAL.type -eq 'Selector') {
        $globalReal = @(Get-GroupRealCandidates -Proxies $proxies -GroupName 'GLOBAL')
        if ($globalReal.Count -gt 0) {
            $targetGroup = 'GLOBAL'
            $candidates = $globalReal
            $currentNode = [string]$proxies.GLOBAL.now
        }
    }

    if (-not $targetGroup) {
        foreach ($p in $proxies.PSObject.Properties) {
            if ($p.Value.type -ne 'Selector') { continue }
            $real = @(Get-GroupRealCandidates -Proxies $proxies -GroupName $p.Name)
            if ($real.Count -gt 0) {
                $targetGroup = [string]$p.Name
                $candidates = $real
                $currentNode = [string]$p.Value.now
                break
            }
        }
    }

    return @{
        Mode        = $mode
        TargetGroup = $targetGroup
        CurrentNode = $currentNode
        Proxies     = $proxies
        Candidates  = $candidates
    }
}

function Get-SingleNodeDelay([string]$NodeName, [int]$TimeoutMs = 0) {
    if (-not $NodeName) { return 0 }
    $t = if ($TimeoutMs -gt 0) { $TimeoutMs } else { $DelayTimeout }
    $reqSec = [int][math]::Ceiling($t / 1000.0) + 2
    try {
        $encNode = [System.Uri]::EscapeDataString($NodeName)
        $encUrl  = [System.Uri]::EscapeDataString($DelayTestUrl)
        $obj = Invoke-ClashApi -Method 'GET' -Path "/proxies/$encNode/delay?url=$encUrl&timeout=$t" -TimeoutSec $reqSec
        if ($obj -and $obj.delay -gt 0) {
            return [int]$obj.delay
        }
    } catch {}
    return 0
}

function Test-NodeBurstUnhealthy([string]$NodeName, [int]$WindowSec = $BurstWindowSec) {
    $deadline = (Get-Date).AddSeconds($WindowSec)
    $total = 0
    $bad = 0
    $timeouts = 0
    $slowSum = 0
    $slowCount = 0

    while ((Get-Date) -lt $deadline -and $total -lt 10) {
        if (-not (Get-Process -Name $TargetProcessName -ErrorAction SilentlyContinue)) {
            return @{
                Trigger        = $false
                Total          = $total
                Bad            = $bad
                Timeouts       = $timeouts
                Ratio          = 0.0
                EffectiveDelay = 0
                Aborted        = $true
            }
        }
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $d = Get-SingleNodeDelay -NodeName $NodeName -TimeoutMs $BurstPingTimeoutMs
        $sw.Stop()
        $total++
        if ($d -le 0) {
            $bad++
            $timeouts++
        } elseif ($d -gt $HighDelayMs) {
            $bad++
            $slowSum += $d
            $slowCount++
        }

        if ($total -lt 10 -and (Get-Date) -lt $deadline) {
            $remMs = 1000 - [int]$sw.ElapsedMilliseconds
            if ($remMs -lt 150) { $remMs = 150 }
            $untilEndMs = [int](($deadline - (Get-Date)).TotalMilliseconds)
            if ($untilEndMs -gt 0) {
                $sleepMs = if ($remMs -lt $untilEndMs) { $remMs } else { $untilEndMs }
                Start-Sleep -Milliseconds $sleepMs
            }
        }
    }

    $ratio = if ($total -gt 0) { [double]$bad / [double]$total } else { 0.0 }
    if ($total -gt 0 -and $timeouts -ge ($total / 2.0)) {
        $effectiveDelay = 0
    } elseif ($slowCount -gt 0) {
        $effectiveDelay = [int][math]::Round($slowSum / $slowCount)
    } else {
        $effectiveDelay = 0
    }

    return @{
        Trigger        = ($total -gt 0 -and $ratio -gt $BurstBadRatio)
        Total          = $total
        Bad            = $bad
        Timeouts       = $timeouts
        Ratio          = $ratio
        EffectiveDelay = $effectiveDelay
        Aborted        = $false
    }
}

function Close-GoogleClashConnections {
    try {
        $resp = Invoke-ClashApi -Method 'GET' -Path '/connections' -TimeoutSec 3
        if (-not $resp -or -not $resp.connections) { return }
        $closed = 0
        foreach ($conn in @($resp.connections)) {
            $hostName = ''
            if ($conn.metadata -and $conn.metadata.host) {
                $hostName = [string]$conn.metadata.host
            }
            if ($conn.id -and $hostName -match '(?i)(googleapis\.com|google\.com|antigravity\.google|googleusercontent\.com|gstatic\.com)$') {
                try {
                    Invoke-ClashApi -Method 'DELETE' -Path "/connections/$($conn.id)" -TimeoutSec 3 | Out-Null
                    $closed++
                } catch {}
            }
        }
        if ($closed -gt 0) {
            Write-Log "Closed $closed stale Google/Antigravity connections."
        }
    } catch {}
}

function Test-GeminiNode {
    # PowerShell 5.1 converts native stderr into terminating NativeCommandError when ErrorActionPreference=Stop
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
    # 1. Google own GeoIP check via YouTube GL country code (mandatory; avoids fake-unlock & Cloudflare CDN misdetection)
    $ytOut = & curl.exe -sL -m 5 -x $ProxyUrl -A 'Mozilla/5.0' 'https://www.youtube.com/' 2>$null
    $ytGl = ''
    if ($LASTEXITCODE -eq 0 -and $ytOut) {
        $ytText = ($ytOut -join "`n")
        if ($ytText -match '"GL":"([A-Z]{2})"') { $ytGl = $matches[1] }
    }
    if (-not $ytGl) {
        return @{ Ok = $false; Reason = 'google_gl_missing'; Loc = '' }
    }
    if ($BlockedLocs -contains $ytGl) {
        return @{ Ok = $false; Reason = "google_blocked_gl:$ytGl"; Loc = $ytGl }
    }
    $loc = $ytGl

    # 2. Real Gemini app availability check
    $ua = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36'
    $out = & curl.exe -sL -m 7 -x $ProxyUrl -A $ua -w "`n__URL__:%{url_effective}`n__CODE__:%{http_code}" 'https://gemini.google.com/app' 2>$null
    if ($LASTEXITCODE -ne 0 -or -not $out) {
        return @{ Ok = $false; Reason = 'gemini_conn_fail'; Loc = $loc }
    }
    $text = ($out -join "`n")
    $finalUrl = ''
    $code = ''
    if ($text -match '__URL__:([^\r\n]+)') { $finalUrl = $matches[1].Trim() }
    if ($text -match '__CODE__:(\d+)') { $code = $matches[1].Trim() }

    if ($code -ne '200') {
        return @{ Ok = $false; Reason = "gemini_http:$code"; Loc = $loc }
    }
    if ($finalUrl -notmatch '^https://gemini\.google\.com/' -or $finalUrl -match '/faq|/sorry/|support\.google\.com') {
        return @{ Ok = $false; Reason = "gemini_redir:$finalUrl"; Loc = $loc }
    }
    if ($text.Length -lt 5000) {
        return @{ Ok = $false; Reason = "gemini_short:$($text.Length)"; Loc = $loc }
    }
    if ($text -match "isn't currently supported|not available in your country") {
        return @{ Ok = $false; Reason = 'gemini_unsupported_text'; Loc = $loc }
    }

    # 3. Google Gemini API real location check (distinguishes API_KEY_INVALID vs FAILED_PRECONDITION)
    $apiOut = & curl.exe -s -m 6 -x $ProxyUrl -X POST -H 'Content-Type: application/json' -d '{}' -w "`n__CODE__:%{http_code}" 'https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent?key=AIzaSyTestInvalidKey' 2>$null
    if ($LASTEXITCODE -ne 0 -or -not $apiOut) {
        return @{ Ok = $false; Reason = 'gemini_api_conn_fail'; Loc = $loc }
    }
    $apiText = ($apiOut -join "`n")
    $apiCode = ''
    if ($apiText -match '__CODE__:(\d+)') { $apiCode = $matches[1].Trim() }
    if ($apiCode -in @('000', '403', '429')) {
        return @{ Ok = $false; Reason = "gemini_api_http:$apiCode"; Loc = $loc }
    }
    if ($apiText -match 'FAILED_PRECONDITION|User location is not supported') {
        return @{ Ok = $false; Reason = 'gemini_api_location_blocked'; Loc = $loc }
    }
    if ($apiText -notmatch 'API_KEY_INVALID|API key not valid') {
        return @{ Ok = $false; Reason = "gemini_api_unexpected:$apiCode"; Loc = $loc }
    }

    # 4. Antigravity / Cloud Code backend endpoint reachability check
    $ccCode = ((& curl.exe -s -m 5 -x $ProxyUrl -o NUL -w '%{http_code}' 'https://daily-cloudcode-pa.googleapis.com/' 2>$null) -join '').Trim()
    if ($LASTEXITCODE -ne 0 -or -not $ccCode -or $ccCode -in @('000', '403', '429')) {
        return @{ Ok = $false; Reason = "cloudcode_fail:$ccCode"; Loc = $loc }
    }
    $agyCode = ((& curl.exe -sI -m 5 -x $ProxyUrl -o NUL -w '%{http_code}' 'https://antigravity.google/' 2>$null) -join '').Trim()
    if (-not $agyCode -or $agyCode -notin @('200', '301', '302', '307', '308')) {
        return @{ Ok = $false; Reason = "antigravity_fail:$agyCode"; Loc = $loc }
    }

    return @{ Ok = $true; Reason = 'ok'; Loc = $loc; Gl = $ytGl; CcCode = $ccCode; AgyCode = $agyCode }
    } finally {
        $ErrorActionPreference = $prevEap
    }
}

function Get-NodeDelays([string]$GroupName, [string[]]$Candidates) {
    $encodedGroup = [System.Uri]::EscapeDataString($GroupName)
    $encodedUrl   = [System.Uri]::EscapeDataString($DelayTestUrl)
    $map = @{}

    # Preferred: Mihomo parallel group delay API
    try {
        $grpDelays = Invoke-ClashApi -Method 'GET' -Path "/group/$encodedGroup/delay?url=$encodedUrl&timeout=$DelayTimeout" -TimeoutSec 12
        if ($grpDelays) {
            foreach ($prop in $grpDelays.PSObject.Properties) {
                $d = [int]$prop.Value
                if ($d -gt 0 -and $d -lt $DelayTimeout -and ($Candidates -contains $prop.Name)) {
                    $map[$prop.Name] = $d
                }
            }
            if ($map.Count -gt 0) { return $map }
        }
    } catch {
        Write-Log "Group delay API unavailable, falling back to per-node parallel check: $($_.Exception.Message)"
    }

    # Fallback: RunspacePool parallel per-node delay check
    $headers = Get-ControllerHeaders
    $pool = [runspacefactory]::CreateRunspacePool(1, 10)
    $pool.Open()
    $jobs = @()
    $sb = {
        param($ctrl, $node, $encUrl, $timeout, $hdrs)
        try {
            [System.Net.WebRequest]::DefaultWebProxy = [System.Net.GlobalProxySelection]::GetEmptyWebProxy()
            $encNode = [System.Uri]::EscapeDataString($node)
            $r = Invoke-WebRequest -Method GET -Uri "$ctrl/proxies/$encNode/delay?url=$encUrl&timeout=$timeout" -Headers $hdrs -TimeoutSec 6 -UseBasicParsing -ErrorAction Stop
            if ($r.RawContentStream -and $r.RawContentStream.Length -gt 0) {
                $r.RawContentStream.Position = 0
                $sr = New-Object System.IO.StreamReader($r.RawContentStream, [System.Text.Encoding]::UTF8)
                $utf8Text = $sr.ReadToEnd()
                $sr.Close()
                $obj = if ($utf8Text.Length -gt 0) { $utf8Text | ConvertFrom-Json } else { $null }
                if ($obj -and $obj.delay -gt 0 -and [int]$obj.delay -lt $timeout) { return @{ Name = $node; Delay = [int]$obj.delay } }
            }
        } catch {}
        return $null
    }
    try {
        foreach ($node in $Candidates) {
            $ps = [powershell]::Create().AddScript($sb).AddArgument($ControllerUrl).AddArgument($node).AddArgument($encodedUrl).AddArgument($DelayTimeout).AddArgument($headers)
            $ps.RunspacePool = $pool
            $jobs += @{ PS = $ps; Handle = $ps.BeginInvoke() }
        }
        foreach ($j in $jobs) {
            $res = $j.PS.EndInvoke($j.Handle)
            $j.PS.Dispose()
            if ($res -and $res.Delay -gt 0) {
                $map[$res.Name] = $res.Delay
            }
        }
    } finally {
        $pool.Close()
        $pool.Dispose()
    }
    return $map
}

function Sort-CandidatesByPriority($DelayMap) {
    $items = foreach ($kv in $DelayMap.GetEnumerator()) {
        $name  = [string]$kv.Key
        $delay = [int]$kv.Value
        # Check DemoteNamePattern FIRST so HK/MO/RU residential nodes stay demoted
        if ($name -match $DemoteNamePattern) {
            $tier = 2
        } elseif ($name -match $PreferNamePattern -and $delay -le $PreferMaxDelayMs) {
            $tier = 0
        } else {
            $tier = 1
        }
        [PSCustomObject]@{
            Name    = $name
            Delay   = $delay
            Tier    = $tier
            Demoted = if ($tier -eq 2) { 1 } else { 0 }
        }
    }
    return @($items | Sort-Object -Property Tier, Delay)
}

function Select-BestGeminiNode(
    [string]$TargetGroup,
    [string[]]$Candidates,
    [string]$PrevNode = '',
    [int]$CurrentDelayMs = 0,
    [int]$MinImprove = 0,
    [string[]]$ExcludeNodes = @()
) {
    Set-StartupUiStatus (U '\u6b63\u5728\u6279\u91cf\u6d4b\u901f\u8282\u70b9...') ("$($Candidates.Count) " + (U '\u4e2a\u5019\u9009\u8282\u70b9'))
    $delayMap = Get-NodeDelays -GroupName $TargetGroup -Candidates $Candidates
    if (-not $delayMap -or $delayMap.Count -eq 0) {
        Write-Log 'No reachable nodes returned latency.'
        return @{ Result = $null; Reason = 'no_reachable' }
    }

    $ordered = Sort-CandidatesByPriority -DelayMap $delayMap
    if ($ExcludeNodes -and $ExcludeNodes.Count -gt 0) {
        $filtered = @($ordered | Where-Object { $ExcludeNodes -notcontains $_.Name })
        if ($filtered.Count -gt 0) {
            $ordered = $filtered
            Write-Log ("Excluded blacklisted nodes: " + ($ExcludeNodes -join ', '))
        } else {
            Write-Log 'All reachable candidates are blacklisted; falling back to full list.'
        }
    }
    if ($CurrentDelayMs -gt 0 -and $MinImprove -gt 0) {
        $maxAllowed = $CurrentDelayMs - $MinImprove
        $ordered = @($ordered | Where-Object { $_.Delay -le $maxAllowed -and $_.Name -ne $PrevNode })
        if ($ordered.Count -eq 0) {
            Write-Log "No candidate faster than ${maxAllowed}ms (current=${CurrentDelayMs}ms, minImprove=${MinImprove}ms); keeping current node."
            return @{ Result = $null; Reason = 'no_better' }
        }
    }

    $topList = @($ordered | Select-Object -First $MaxCandidates)
    Write-Log ("Reachable candidates (top $($topList.Count)): " + (($topList | ForEach-Object { "$($_.Name)=$($_.Delay)ms[t$($_.Tier)]" }) -join ', '))

    $encodedGroup = [System.Uri]::EscapeDataString($TargetGroup)
    $consecSwitchFail = 0
    $idx = 0
    foreach ($item in $topList) {
        if (Test-StartupUiCancelled) {
            if ($PrevNode -and ($Candidates -contains $PrevNode)) {
                try {
                    Invoke-ClashApi -Method 'PUT' -Path "/proxies/$encodedGroup" -BodyObj @{ name = $PrevNode } -TimeoutSec 5 | Out-Null
                } catch {}
            }
            return @{ Result = $null; Reason = 'cancelled' }
        }
        $idx++
        $nodeName = $item.Name
        $pingMs   = $item.Delay
        Set-StartupUiStatus ((U '\u6b63\u5728\u6821\u9a8c\u5019\u9009\u8282\u70b9') + " ($idx/$($topList.Count))...") "$nodeName (${pingMs}ms)"
        Write-Log "Trying node: $nodeName (${pingMs}ms, tier=$($item.Tier))"
        try {
            Invoke-ClashApi -Method 'PUT' -Path "/proxies/$encodedGroup" -BodyObj @{ name = $nodeName } -TimeoutSec 5 | Out-Null
            $consecSwitchFail = 0
        } catch {
            Write-Log "  Switch failed: $($_.Exception.Message)"
            $consecSwitchFail++
            if ($consecSwitchFail -ge 2) {
                Write-Log "Aborting node scan after $consecSwitchFail consecutive switch failures (profile switched or controller restarting)."
                return @{ Result = $null; Reason = 'switch_aborted' }
            }
            continue
        }
        Start-Sleep -Milliseconds 150
        $check = Test-GeminiNode
        if ($check.Ok) {
            Close-GoogleClashConnections
            Set-StartupUiStatus (U '\u8282\u70b9\u5c31\u7eea\uff0c\u6b63\u5728\u542f\u52a8 Antigravity...') "$nodeName (${pingMs}ms, $($check.Loc))"
            Write-Log "SELECTED: $nodeName (${pingMs}ms, tier=$($item.Tier), loc=$($check.Loc), gl=$($check.Gl), cloudcode=$($check.CcCode), agy=$($check.AgyCode))"
            return @{
                Result = @{ Name = $nodeName; Ping = $pingMs; Loc = $check.Loc; Gl = $check.Gl; CcCode = $check.CcCode; AgyCode = $check.AgyCode }
                Reason = 'ok'
            }
        } else {
            Write-Log "  Rejected: $($check.Reason) (loc=$($check.Loc))"
        }
    }

    # Restore previous node so we never leave the user stranded on a failed/blocked candidate
    if ($PrevNode -and ($Candidates -contains $PrevNode)) {
        try {
            Invoke-ClashApi -Method 'PUT' -Path "/proxies/$encodedGroup" -BodyObj @{ name = $PrevNode } -TimeoutSec 5 | Out-Null
            Write-Log "Restored previous node: $PrevNode"
        } catch {
            Write-Log "Failed to restore previous node ${PrevNode}: $($_.Exception.Message)"
        }
    }
    return @{ Result = $null; Reason = 'no_gemini_node'; TriedCount = $topList.Count }
}

function Wait-WhileProcessAlive([int]$Seconds) {
    $remaining = $Seconds
    while ($remaining -gt 0) {
        $chunk = if ($remaining -gt 5) { 5 } else { $remaining }
        Start-Sleep -Seconds $chunk
        $remaining -= $chunk
        if (-not (Get-Process -Name $TargetProcessName -ErrorAction SilentlyContinue)) {
            return $false
        }
    }
    return $true
}

function Start-FlClashDetached {
    try {
        $si = New-CimInstance -ClassName Win32_ProcessStartup -Property @{ ShowWindow = [uint16]7 } -ClientOnly
        $res = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{
            CommandLine               = "`"$FlClashExe`""
            ProcessStartupInformation = $si
        }
        if ($res -and $res.ReturnValue -eq 0) {
            return
        }
        Write-Log ("WMI FlClash launch returned code " + $(if ($res) { $res.ReturnValue } else { 'null' }) + '; falling back to Start-Process.')
    } catch {
        Write-Log "WMI FlClash launch failed: $($_.Exception.Message); falling back to Start-Process."
    }
    Start-Process -FilePath $FlClashExe -WindowStyle Minimized
}

function Ensure-ByomGatewayBestEffort {
    try {
        $byomHost = '127.0.0.1'
        $byomPort = 24180
        $byomExe = Join-Path $env:LOCALAPPDATA 'agy-byom\bin\agy-byom.exe'
        Set-StartupUiStatus (U '\u6b63\u5728\u68c0\u67e5 BYOM \u6a21\u578b\u7f51\u5173...') "${byomHost}:${byomPort}"
        if (Test-TcpPort -TargetHost $byomHost -Port $byomPort -TimeoutMs 250) {
            Write-Log "BYOM gateway ${byomHost}:${byomPort} is already listening; skipping."
            return
        }
        if (-not (Test-Path -LiteralPath $byomExe)) {
            Write-Log "WARN: BYOM gateway executable not found at: $byomExe; skipping."
            return
        }
        Write-Log "BYOM gateway ${byomHost}:${byomPort} not listening; starting agy-byom serve..."
        Set-StartupUiStatus (U '\u6b63\u5728\u542f\u52a8 BYOM \u6a21\u578b\u7f51\u5173...') (U '\u7b49\u5f85 24180 \u7aef\u53e3\u5c31\u7eea\uff08\u5931\u8d25\u4e0d\u963b\u65ad\uff09...')
        $launched = $false
        try {
            $si = New-CimInstance -ClassName Win32_ProcessStartup -Property @{ ShowWindow = [uint16]0 } -ClientOnly
            $res = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{
                CommandLine               = "`"$byomExe`" serve"
                ProcessStartupInformation = $si
            }
            if ($res -and $res.ReturnValue -eq 0) {
                $launched = $true
            } else {
                Write-Log ("WARN: WMI BYOM launch returned code " + $(if ($res) { $res.ReturnValue } else { 'null' }) + '; falling back to Start-Process.')
            }
        } catch {
            Write-Log "WARN: WMI BYOM launch failed: $($_.Exception.Message); falling back to Start-Process."
        }
        if (-not $launched) {
            Start-Process -FilePath $byomExe -ArgumentList 'serve' -WindowStyle Hidden
        }
        for ($i = 0; $i -lt 10; $i++) {
            if (Test-StartupUiCancelled) { return }
            Start-Sleep -Milliseconds 500
            if (Test-TcpPort -TargetHost $byomHost -Port $byomPort -TimeoutMs 250) {
                Write-Log "BYOM gateway ${byomHost}:${byomPort} is now ready."
                return
            }
        }
        Write-Log "WARN: BYOM gateway did not become ready within 5s; continuing startup."
        Set-StartupUiStatus (U 'BYOM \u7f51\u5173\u542f\u52a8\u8d85\u65f6\uff0c\u5df2\u8df3\u8fc7\u7ee7\u7eed\u542f\u52a8') ''
    } catch {
        Write-Log "WARN: Ensure-ByomGatewayBestEffort failed: $($_.Exception.Message); continuing startup."
    }
}

function Ensure-FlClashReady([switch]$AllowPopup) {
    $ctrlUri = [System.Uri]$ControllerUrl
    $portOk = Test-TcpPort -TargetHost $ProxyHost -Port $ProxyPort -TimeoutMs 300
    $ctrlOk = $false
    if (Test-TcpPort -TargetHost $ctrlUri.Host -Port $ctrlUri.Port -TimeoutMs 300) {
        try {
            $null = Invoke-ClashApi -Method 'GET' -Path '/version' -TimeoutSec 2
            $ctrlOk = $true
        } catch {}
    }
    $uiUp = [bool](Get-Process -Name 'FlClash' -ErrorAction SilentlyContinue)
    if ($portOk -and $ctrlOk -and $uiUp) { return $true }

    if (-not (Test-Path -LiteralPath $FlClashExe)) {
        Write-Log "FlClash executable not found at: $FlClashExe"
        if ($AllowPopup) {
            Show-Popup "FlClash not found at: $FlClashExe" -Icon 'Error' | Out-Null
        }
        return $false
    }

    try {
        Start-FlClashDetached
    } catch {
        Write-Log "Failed to start FlClash: $($_.Exception.Message)"
        return $false
    }

    $deadline = (Get-Date).AddSeconds($WaitPortSec)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 500
        $uiUpNow = [bool](Get-Process -Name 'FlClash' -ErrorAction SilentlyContinue)
        if ($uiUpNow -and (Test-TcpPort -TargetHost $ProxyHost -Port $ProxyPort -TimeoutMs 300) -and (Test-TcpPort -TargetHost $ctrlUri.Host -Port $ctrlUri.Port -TimeoutMs 300)) {
            try {
                $null = Invoke-ClashApi -Method 'GET' -Path '/version' -TimeoutSec 2
                return $true
            } catch {}
        }
    }

    Write-Log "Timeout waiting for FlClash ports $ProxyPort/$($ctrlUri.Port)."
    if ($AllowPopup) {
        $msg = "FlClash proxy port $ProxyHost`:$ProxyPort is not ready after ${WaitPortSec}s.`nPlease open FlClash and enable Auto Run, then retry."
        Show-Popup $msg -Icon 'Warning' | Out-Null
    }
    return $false
}

function Read-NewLogText([string]$Path, [ref]$Offset) {
    if (-not (Test-Path -LiteralPath $Path)) { return '' }
    $fs = $null
    try {
        $fs = [System.IO.FileStream]::new($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
        $len = $fs.Length
        if ($len -lt [int64]$Offset.Value) {
            $Offset.Value = [int64]0
        }
        if ($len -eq [int64]$Offset.Value) {
            return ''
        }
        $startPos = [int64]$Offset.Value
        $delta = $len - $startPos
        if ($delta -gt 65536) {
            $startPos = $len - 65536
            $delta = 65536
        }
        [void]$fs.Seek($startPos, [System.IO.SeekOrigin]::Begin)
        $buf = New-Object byte[] ([int]$delta)
        $readTotal = 0
        while ($readTotal -lt $buf.Length) {
            $n = $fs.Read($buf, $readTotal, $buf.Length - $readTotal)
            if ($n -le 0) { break }
            $readTotal += $n
        }
        $Offset.Value = $fs.Position
        if ($readTotal -gt 0) {
            return [System.Text.Encoding]::UTF8.GetString($buf, 0, $readTotal)
        }
    } catch {
    } finally {
        if ($null -ne $fs) { $fs.Dispose() }
    }
    return ''
}

function Get-ActiveBlacklist($BlacklistTable) {
    if (-not $BlacklistTable) { return @() }
    $now = Get-Date
    $expired = @()
    foreach ($kv in @($BlacklistTable.GetEnumerator())) {
        if ($kv.Value -le $now) {
            $expired += $kv.Key
        }
    }
    foreach ($k in $expired) {
        $BlacklistTable.Remove($k)
    }
    return @($BlacklistTable.Keys)
}

function Load-Blacklist {
    $table = @{}
    if (-not (Test-Path -LiteralPath $BlacklistFile)) { return $table }
    try {
        $json = [System.IO.File]::ReadAllText($BlacklistFile, [System.Text.Encoding]::UTF8)
        if (-not $json -or -not $json.Trim()) { return $table }
        $obj = $json | ConvertFrom-Json
        if (-not $obj) { return $table }
        $now = Get-Date
        foreach ($prop in $obj.PSObject.Properties) {
            try {
                $exp = [datetime]::Parse([string]$prop.Value, [System.Globalization.CultureInfo]::InvariantCulture)
                if ($exp -gt $now) {
                    $table[[string]$prop.Name] = $exp
                }
            } catch {}
        }
    } catch {
        Write-Log "Failed to load blacklist: $($_.Exception.Message)"
    }
    return $table
}

function Save-Blacklist($BlacklistTable) {
    try {
        $null = Get-ActiveBlacklist -BlacklistTable $BlacklistTable
        $out = [ordered]@{}
        foreach ($kv in @($BlacklistTable.GetEnumerator())) {
            $out[[string]$kv.Key] = $kv.Value.ToString('yyyy-MM-ddTHH:mm:ss', [System.Globalization.CultureInfo]::InvariantCulture)
        }
        $json = if ($out.Count -gt 0) { $out | ConvertTo-Json -Compress } else { '{}' }
        [System.IO.File]::WriteAllText($BlacklistFile, $json, (New-Object System.Text.UTF8Encoding($false)))
    } catch {
        Write-Log "Failed to save blacklist: $($_.Exception.Message)"
    }
}

function Get-FlClashProfiles {
    $currentId = ''
    $allIds = @()
    try {
        if (Test-Path -LiteralPath $ClashPrefsPath) {
            $raw = [System.IO.File]::ReadAllText($ClashPrefsPath, [System.Text.Encoding]::UTF8)
            if ($raw -match '\\"currentProfileId\\":(\d+)') {
                $currentId = [string]$matches[1]
            }
        }
        if (Test-Path -LiteralPath $ClashProfilesDir) {
            $allIds = @(Get-ChildItem -LiteralPath $ClashProfilesDir -Filter '*.yaml' -File -ErrorAction SilentlyContinue |
                Where-Object { $_.BaseName -match '^\d+$' } |
                Sort-Object -Property BaseName |
                ForEach-Object { [string]$_.BaseName })
        }
    } catch {
        Write-Log "Failed to enumerate FlClash profiles: $($_.Exception.Message)"
    }
    $otherIds = @($allIds | Where-Object { $_ -ne $currentId })
    return @{
        CurrentId = $currentId
        AllIds    = $allIds
        OtherIds  = $otherIds
    }
}

function Switch-FlClashProfile([string]$TargetProfileId) {
    $targetYaml = Join-Path $ClashProfilesDir "$TargetProfileId.yaml"
    if (-not (Test-Path -LiteralPath $targetYaml) -or -not (Test-Path -LiteralPath $ClashPrefsPath)) {
        Write-Log "Cannot switch profile: missing $targetYaml or $ClashPrefsPath."
        return $false
    }
    try {
        $raw = [System.IO.File]::ReadAllText($ClashPrefsPath, [System.Text.Encoding]::UTF8)
        if ($raw -notmatch '\\"currentProfileId\\":\d+') {
            Write-Log 'Cannot switch profile: currentProfileId key not found in shared_preferences.json.'
            return $false
        }

        # Capture current controller proxy names before switching
        $beforeNames = @()
        $ctrlUri = [System.Uri]$ControllerUrl
        if (Test-TcpPort -TargetHost $ctrlUri.Host -Port $ctrlUri.Port -TimeoutMs 300) {
            try {
                $beforeResp = Invoke-ClashApi -Method 'GET' -Path '/proxies' -TimeoutSec 3
                if ($beforeResp -and $beforeResp.proxies) {
                    $beforeNames = @($beforeResp.proxies.PSObject.Properties.Name)
                }
            } catch {}
        }

        # Extract proxy names from target profile YAML to verify real reload in FlClashCore
        $targetNames = @()
        $yamlLines = [System.IO.File]::ReadAllLines($targetYaml, [System.Text.Encoding]::UTF8)
        foreach ($yl in $yamlLines) {
            if ($yl -match '^\s*-\s*\{?\s*name:\s*[''"]?([^,''"}\r\n]+)') {
                $nm = $matches[1].Trim()
                if ($nm -and ($nm -notmatch $SkipNamePattern) -and ($targetNames -notcontains $nm)) {
                    $targetNames += $nm
                }
            }
        }
        $uniqueTargetNames = @($targetNames | Where-Object { $beforeNames -notcontains $_ })

        Copy-Item -LiteralPath $ClashPrefsPath -Destination $ClashPrefsBackup -Force

        $updated = [regex]::Replace($raw, '\\"currentProfileId\\":\d+', ('\"currentProfileId\":' + $TargetProfileId))
        $updated = [regex]::Replace($updated, '\\"tproxy-port\\":0,\\"mode\\":\\"rule\\",\\"allow-lan\\":', '\"tproxy-port\":0,\"mode\":\"global\",\"allow-lan\":')

        Stop-Process -Name 'FlClash' -Force -ErrorAction SilentlyContinue
        for ($i = 0; $i -lt 10; $i++) {
            if (-not (Get-Process -Name 'FlClash' -ErrorAction SilentlyContinue)) { break }
            Start-Sleep -Milliseconds 300
        }

        [System.IO.File]::WriteAllText($ClashPrefsPath, $updated, (New-Object System.Text.UTF8Encoding($false)))

        # Always relaunch FlClash.exe even if FlClashHelperService kept FlClashCore.exe ports open
        Start-FlClashDetached
        $deadline = (Get-Date).AddSeconds($WaitPortSec)
        $reloaded = $false
        while ((Get-Date) -lt $deadline) {
            Start-Sleep -Milliseconds 500
            $uiUp = [bool](Get-Process -Name 'FlClash' -ErrorAction SilentlyContinue)
            if (-not $uiUp) { continue }
            if (-not (Test-TcpPort -TargetHost $ProxyHost -Port $ProxyPort -TimeoutMs 300)) { continue }
            if (-not (Test-TcpPort -TargetHost $ctrlUri.Host -Port $ctrlUri.Port -TimeoutMs 300)) { continue }
            try {
                $loadedResp = Invoke-ClashApi -Method 'GET' -Path '/proxies' -TimeoutSec 3
                if ($loadedResp -and $loadedResp.proxies) {
                    $loadedProps = @($loadedResp.proxies.PSObject.Properties.Name)
                    if ($uniqueTargetNames.Count -gt 0) {
                        foreach ($probe in $uniqueTargetNames) {
                            if ($loadedProps -contains $probe) {
                                $reloaded = $true
                                break
                            }
                        }
                    } elseif ($targetNames.Count -gt 0) {
                        foreach ($probe in $targetNames) {
                            if ($loadedProps -contains $probe) {
                                $reloaded = $true
                                break
                            }
                        }
                    } else {
                        $reloaded = $true
                    }
                    if ($reloaded) { break }
                }
            } catch {}
        }

        if ($reloaded) {
            Write-Log "Switched FlClash profile -> $TargetProfileId (verified in controller)"
            return $true
        } else {
            Write-Log "FlClash failed to load profile $TargetProfileId within ${WaitPortSec}s; stopping FlClash and restoring backup."
            Stop-Process -Name 'FlClash' -Force -ErrorAction SilentlyContinue
            for ($i = 0; $i -lt 10; $i++) {
                if (-not (Get-Process -Name 'FlClash' -ErrorAction SilentlyContinue)) { break }
                Start-Sleep -Milliseconds 300
            }
            Copy-Item -LiteralPath $ClashPrefsBackup -Destination $ClashPrefsPath -Force
            Start-FlClashDetached
            return $false
        }
    } catch {
        Write-Log "Switch-FlClashProfile failed ($TargetProfileId): $($_.Exception.Message)"
        try {
            Stop-Process -Name 'FlClash' -Force -ErrorAction SilentlyContinue
            for ($i = 0; $i -lt 10; $i++) {
                if (-not (Get-Process -Name 'FlClash' -ErrorAction SilentlyContinue)) { break }
                Start-Sleep -Milliseconds 300
            }
            if (Test-Path -LiteralPath $ClashPrefsBackup) {
                Copy-Item -LiteralPath $ClashPrefsBackup -Destination $ClashPrefsPath -Force
            }
            Start-FlClashDetached
        } catch {}
        return $false
    }
}

function Select-NodeWithProfileFailover(
    [string]$TargetGroup,
    [string[]]$Candidates,
    [string]$PrevNode = '',
    [int]$CurrentDelayMs = 0,
    [int]$MinImprove = 0,
    [string[]]$ExcludeNodes = @(),
    [bool]$AllowProfileFailover = $true,
    [switch]$IsWatch
) {
    $sel = Select-BestGeminiNode -TargetGroup $TargetGroup -Candidates $Candidates -PrevNode $PrevNode -CurrentDelayMs $CurrentDelayMs -MinImprove $MinImprove -ExcludeNodes $ExcludeNodes
    if ($sel.Result -or $sel.Reason -in @('cancelled', 'no_better', 'switch_aborted')) {
        return $sel
    }
    if (-not $AllowProfileFailover -or $sel.Reason -notin @('no_reachable', 'no_gemini_node')) {
        return $sel
    }

    if ($IsWatch) {
        $sinceFo = ((Get-Date) - $script:LastProfileFailoverTime).TotalSeconds
        if ($sinceFo -lt $ProfileFailoverCooldownSec) {
            Write-Log ("Profile failover cooldown active (" + [int][math]::Round($sinceFo) + "s < ${ProfileFailoverCooldownSec}s); staying on current profile.")
            return $sel
        }
    }

    $profs = Get-FlClashProfiles
    if (-not $profs.OtherIds -or $profs.OtherIds.Count -eq 0) {
        return $sel
    }

    foreach ($nextId in $profs.OtherIds) {
        if (Test-StartupUiCancelled) {
            return @{ Result = $null; Reason = 'cancelled' }
        }
        Set-StartupUiStatus (U '\u5f53\u524d\u8ba2\u9605\u65e0\u53ef\u7528\u8282\u70b9\uff0c\u6b63\u5728\u5207\u6362\u5907\u7528\u8ba2\u9605...') "Profile $nextId"
        Write-Log "No working node in profile $($profs.CurrentId); failing over to backup profile $nextId..."
        if ($IsWatch) {
            $script:LastProfileFailoverTime = Get-Date
        }
        if (Switch-FlClashProfile -TargetProfileId $nextId) {
            try {
                $newInfo = Get-TargetGroupAndProxies
                if ($newInfo.TargetGroup -and $newInfo.Candidates.Count -gt 0) {
                    $sel2 = Select-BestGeminiNode -TargetGroup $newInfo.TargetGroup -Candidates $newInfo.Candidates -PrevNode $newInfo.CurrentNode -CurrentDelayMs 0 -MinImprove 0 -ExcludeNodes $ExcludeNodes
                    if ($sel2.Result -or $sel2.Reason -eq 'cancelled') {
                        $sel2['FailedOverProfile'] = $nextId
                        return $sel2
                    }
                }
            } catch {
                Write-Log "Failover profile $nextId selection failed: $($_.Exception.Message)"
            }
        }
    }

    $sel['TriedAllProfiles'] = $true
    return $sel
}

function Stop-ExistingWatcher {
    if (-not (Test-Path -LiteralPath $PidFile)) { return }
    try {
        $raw = (Get-Content -LiteralPath $PidFile -Raw -ErrorAction SilentlyContinue).Trim()
        $oldPid = 0
        if ([int]::TryParse($raw, [ref]$oldPid) -and $oldPid -gt 0 -and $oldPid -ne $PID) {
            $proc = Get-CimInstance Win32_Process -Filter "ProcessId=$oldPid" -ErrorAction SilentlyContinue
            if ($proc -and $proc.Name -match '^powershell' -and $proc.CommandLine -match 'ensure-flclash-gemini\.ps1' -and $proc.CommandLine -match '-Watch') {
                Stop-Process -Id $oldPid -Force -ErrorAction SilentlyContinue
                Write-Log "Replaced previous watcher PID=$oldPid"
            }
        }
    } catch {}
}

# ==================== Watch Mode ====================
if ($Watch) {
    $ctrlUri = [System.Uri]$ControllerUrl
    Stop-ExistingWatcher
    Set-Content -LiteralPath $PidFile -Value "$PID" -Encoding ASCII
    try {
        $badPctCfg = [math]::Round($BurstBadRatio * 100, 0)
        Write-Log "=== Watch started (PID=$PID, target=$TargetProcessName, mode=global-only, tick=${WatchTickSec}s, interval=${WatchIntervalSec}s, highDelay=${HighDelayMs}ms, burst=${BurstWindowSec}s, badRatio>${badPctCfg}%, minImprove=${MinImproveMs}ms, logWatch=on) ==="

        $nodeBlacklist = Load-Blacklist
        $loadedBl = Get-ActiveBlacklist -BlacklistTable $nodeBlacklist
        if ($loadedBl.Count -gt 0) {
            Write-Log ("Loaded persistent blacklist ($($loadedBl.Count)): " + ($loadedBl -join ', '))
        }
        $lastSwitchTime = [datetime]::MinValue
        $lastLogTriggerTime = [datetime]::MinValue
        $lastFlClashStartTime = [datetime]::MinValue
        $lastPeriodicCheck = [datetime]::MinValue
        $lsLogOffset = if (Test-Path -LiteralPath $LsLogFile) { [int64](Get-Item -LiteralPath $LsLogFile).Length } else { [int64]0 }

        # Wait briefly for target process to appear
        $found = $false
        $waitDeadline = (Get-Date).AddSeconds($WatchIdleGraceSec)
        while ((Get-Date) -lt $waitDeadline) {
            if (Get-Process -Name $TargetProcessName -ErrorAction SilentlyContinue) {
                $found = $true
                break
            }
            Start-Sleep -Seconds 2
        }
        if (-not $found) {
            Write-Log "Watch exit: process '$TargetProcessName' not found within ${WatchIdleGraceSec}s."
            exit 0
        }

        while ($true) {
            if (-not (Wait-WhileProcessAlive -Seconds $WatchTickSec)) {
                Write-Log "Watch exit: process '$TargetProcessName' closed."
                break
            }

            # A. Auto-start FlClash VPN if port 7890 or controller 9090 is down
            $proxyUp = Test-TcpPort -TargetHost $ProxyHost -Port $ProxyPort -TimeoutMs 250
            $ctrlUp  = Test-TcpPort -TargetHost $ctrlUri.Host -Port $ctrlUri.Port -TimeoutMs 250
            if (-not $proxyUp -or -not $ctrlUp) {
                $sinceStart = ((Get-Date) - $lastFlClashStartTime).TotalSeconds
                if ($sinceStart -ge $FlClashAutoStartCooldownSec) {
                    $lastFlClashStartTime = Get-Date
                    Write-Log "Watch trigger: FlClash VPN down (7890=$proxyUp, 9090=$ctrlUp); auto-starting FlClash..."
                    if (Ensure-FlClashReady) {
                        Write-Log 'Watch: FlClash VPN restored; selecting verified Gemini node...'
                        try {
                            $info = Get-TargetGroupAndProxies
                            if ($info.TargetGroup -and $info.Candidates.Count -gt 0) {
                                $excl = Get-ActiveBlacklist -BlacklistTable $nodeBlacklist
                                $sel = Select-NodeWithProfileFailover -TargetGroup $info.TargetGroup -Candidates $info.Candidates -PrevNode $info.CurrentNode -CurrentDelayMs 0 -MinImprove 0 -ExcludeNodes $excl -IsWatch
                                if ($sel.Result) {
                                    $lastSwitchTime = Get-Date
                                    Write-Log "WATCH_SWITCHED: vpn_restart -> $($sel.Result.Name) ($($sel.Result.Ping)ms, loc=$($sel.Result.Loc), gl=$($sel.Result.Gl))"
                                }
                            }
                        } catch {
                            Write-Log "Watch post-restart selection failed: $($_.Exception.Message)"
                        }
                        if (Test-Path -LiteralPath $LsLogFile) {
                            $lsLogOffset = [int64](Get-Item -LiteralPath $LsLogFile).Length
                        }
                    }
                }
                continue
            }

            # B. Real-time Antigravity language_server.log error watcher
            $newLog = Read-NewLogText -Path $LsLogFile -Offset ([ref]$lsLogOffset)
            if ($newLog -and (((Get-Date) - $lastSwitchTime).TotalSeconds -ge $PostSwitchLogGraceSec)) {
                $isLocBlocked = ($newLog -match '(?:agent executor error|transport error).*?(?:User location is not supported|FAILED_PRECONDITION)|PERMISSION_DENIED.*Your location is not eligible')
                $isNetErr = (-not $isLocBlocked) -and ($newLog -match '(?:cloudcode-pa\.googleapis\.com|oauth2\.googleapis\.com).*(?:EOF|proxyconnect|connection refused|context deadline|i/o timeout|connection reset|TLS handshake|no such host|unexpected EOF|wsarecv|forcibly closed|actively refused)')
                if (($isLocBlocked -or $isNetErr) -and (((Get-Date) - $lastLogTriggerTime).TotalSeconds -ge $LogSwitchCooldownSec)) {
                    $lastLogTriggerTime = Get-Date
                    $info = $null
                    try {
                        $info = Get-TargetGroupAndProxies
                    } catch {
                        Write-Log "Watch [LOG] API read failed: $($_.Exception.Message)"
                    }
                    if ($info -and $info.TargetGroup -and $info.Candidates.Count -gt 0) {
                        $cur = $info.CurrentNode
                        $isRealCur = ($cur -and $info.Proxies.PSObject.Properties[$cur] -and ($MetaTypes -notcontains [string]$info.Proxies.$cur.type) -and ($cur -notmatch $SkipNamePattern))
                        if ($isLocBlocked) {
                            if ($isRealCur) {
                                $nodeBlacklist[$cur] = (Get-Date).AddMinutes($LocationBlockBlacklistMin)
                                Save-Blacklist -BlacklistTable $nodeBlacklist
                            }
                            Write-Log "Watch trigger [LOG]: location blocked (FAILED_PRECONDITION) on '$cur'; blacklisted ${LocationBlockBlacklistMin}m and switching..."
                            $excl = Get-ActiveBlacklist -BlacklistTable $nodeBlacklist
                            $sel = Select-NodeWithProfileFailover -TargetGroup $info.TargetGroup -Candidates $info.Candidates -PrevNode $cur -CurrentDelayMs 0 -MinImprove 0 -ExcludeNodes $excl -IsWatch
                            if ($sel.Result) {
                                $lastSwitchTime = Get-Date
                                Write-Log "WATCH_SWITCHED: $cur (loc_blocked) -> $($sel.Result.Name) ($($sel.Result.Ping)ms, loc=$($sel.Result.Loc), gl=$($sel.Result.Gl))"
                            }
                            if (Test-Path -LiteralPath $LsLogFile) {
                                $lsLogOffset = [int64](Get-Item -LiteralPath $LsLogFile).Length
                            }
                            continue
                        } else {
                            $netCheck = Test-GeminiNode
                            if (-not $netCheck.Ok) {
                                if ($isRealCur) {
                                    $nodeBlacklist[$cur] = (Get-Date).AddMinutes($NetErrorBlacklistMin)
                                    Save-Blacklist -BlacklistTable $nodeBlacklist
                                }
                                Write-Log "Watch trigger [LOG]: network error on '$cur' ($($netCheck.Reason)); blacklisted ${NetErrorBlacklistMin}m and switching..."
                                $excl = Get-ActiveBlacklist -BlacklistTable $nodeBlacklist
                                $sel = Select-NodeWithProfileFailover -TargetGroup $info.TargetGroup -Candidates $info.Candidates -PrevNode $cur -CurrentDelayMs 0 -MinImprove 0 -ExcludeNodes $excl -IsWatch
                                if ($sel.Result) {
                                    $lastSwitchTime = Get-Date
                                    Write-Log "WATCH_SWITCHED: $cur ($($netCheck.Reason)) -> $($sel.Result.Name) ($($sel.Result.Ping)ms, loc=$($sel.Result.Loc), gl=$($sel.Result.Gl))"
                                }
                                if (Test-Path -LiteralPath $LsLogFile) {
                                    $lsLogOffset = [int64](Get-Item -LiteralPath $LsLogFile).Length
                                }
                                continue
                            }
                        }
                    }
                }
            }

            # C. Periodic health check (every WatchIntervalSec)
            if (((Get-Date) - $lastPeriodicCheck).TotalSeconds -lt $WatchIntervalSec) {
                continue
            }
            $lastPeriodicCheck = Get-Date

            try {
                $info = Get-TargetGroupAndProxies
            } catch {
                Write-Log "Watch API read failed: $($_.Exception.Message)"
                continue
            }

            if (-not $info.TargetGroup -or $info.Candidates.Count -eq 0) {
                continue
            }

            $currentNode = $info.CurrentNode
            $isInvalidNode = (-not $currentNode) -or (-not $info.Proxies.PSObject.Properties[$currentNode]) -or ($MetaTypes -contains [string]$info.Proxies.$currentNode.type) -or ($currentNode -match $SkipNamePattern)

            if ($isInvalidNode) {
                Write-Log "Watch trigger: invalid current node '$currentNode'; re-selecting Gemini node."
                $excl = Get-ActiveBlacklist -BlacklistTable $nodeBlacklist
                $sel = Select-NodeWithProfileFailover -TargetGroup $info.TargetGroup -Candidates $info.Candidates -PrevNode $currentNode -CurrentDelayMs 0 -MinImprove 0 -ExcludeNodes $excl -IsWatch
                if ($sel.Result) {
                    $lastSwitchTime = Get-Date
                    Write-Log "WATCH_SWITCHED: $currentNode (invalid) -> $($sel.Result.Name) ($($sel.Result.Ping)ms, loc=$($sel.Result.Loc), gl=$($sel.Result.Gl))"
                }
                if (Test-Path -LiteralPath $LsLogFile) {
                    $lsLogOffset = [int64](Get-Item -LiteralPath $LsLogFile).Length
                }
                continue
            }

            if ($currentNode -match $DemoteNamePattern) {
                $driftCheck = Test-GeminiNode
                if (-not $driftCheck.Ok) {
                    Write-Log "Watch trigger: node=$currentNode failed Gemini check ($($driftCheck.Reason)); re-selecting."
                    $excl = Get-ActiveBlacklist -BlacklistTable $nodeBlacklist
                    $sel = Select-NodeWithProfileFailover -TargetGroup $info.TargetGroup -Candidates $info.Candidates -PrevNode $currentNode -CurrentDelayMs 0 -MinImprove 0 -ExcludeNodes $excl -IsWatch
                    if ($sel.Result) {
                        $lastSwitchTime = Get-Date
                        Write-Log "WATCH_SWITCHED: $currentNode ($($driftCheck.Reason)) -> $($sel.Result.Name) ($($sel.Result.Ping)ms, loc=$($sel.Result.Loc), gl=$($sel.Result.Gl))"
                    }
                    if (Test-Path -LiteralPath $LsLogFile) {
                        $lsLogOffset = [int64](Get-Item -LiteralPath $LsLogFile).Length
                    }
                    continue
                }
            }

            $curDelay = Get-SingleNodeDelay -NodeName $currentNode
            if ($curDelay -gt 0 -and $curDelay -le $HighDelayMs) {
                continue
            }

            Write-Log "Watch trigger: node=$currentNode initialDelay=${curDelay}ms; starting ${BurstWindowSec}s burst check..."
            $burst = Test-NodeBurstUnhealthy -NodeName $currentNode -WindowSec $BurstWindowSec
            if ($burst.Aborted) {
                Write-Log "Watch exit: process '$TargetProcessName' closed during burst check."
                break
            }
            $pct = [math]::Round($burst.Ratio * 100, 1)
            Write-Log "Watch burst result: node=$currentNode bad=$($burst.Bad)/$($burst.Total) (${pct}%, timeouts=$($burst.Timeouts), effectiveDelay=$($burst.EffectiveDelay)ms)"

            if (-not $burst.Trigger) {
                continue
            }

            $sinceSwitch = [int][math]::Round(((Get-Date) - $lastSwitchTime).TotalSeconds)
            if ($burst.EffectiveDelay -gt 0 -and $sinceSwitch -lt $WatchCooldownSec) {
                Write-Log "Watch cooldown active (${sinceSwitch}s < ${WatchCooldownSec}s); skipping slow-node switch."
                continue
            }

            $minImp = if ($burst.EffectiveDelay -gt 0) { $MinImproveMs } else { 0 }
            $excl = Get-ActiveBlacklist -BlacklistTable $nodeBlacklist
            $sel = Select-NodeWithProfileFailover -TargetGroup $info.TargetGroup -Candidates $info.Candidates -PrevNode $currentNode -CurrentDelayMs $burst.EffectiveDelay -MinImprove $minImp -ExcludeNodes $excl -AllowProfileFailover ($burst.EffectiveDelay -eq 0) -IsWatch
            if ($sel.Result) {
                $lastSwitchTime = Get-Date
                Write-Log "WATCH_SWITCHED: $currentNode (burst ${pct}%, $($burst.EffectiveDelay)ms) -> $($sel.Result.Name) ($($sel.Result.Ping)ms, loc=$($sel.Result.Loc), gl=$($sel.Result.Gl))"
            }
            if (Test-Path -LiteralPath $LsLogFile) {
                $lsLogOffset = [int64](Get-Item -LiteralPath $LsLogFile).Length
            }
        }
    } catch {
        Write-Log "FATAL Watch error (line $($_.InvocationInfo.ScriptLineNumber)): $($_.Exception.Message)"
    } finally {
        if (Test-Path -LiteralPath $PidFile) {
            try {
                $curPidText = (Get-Content -LiteralPath $PidFile -Raw -ErrorAction SilentlyContinue).Trim()
                if ($curPidText -eq "$PID") {
                    Remove-Item -LiteralPath $PidFile -Force -ErrorAction SilentlyContinue
                }
            } catch {}
        }
    }
    exit 0
}

# ==================== Startup Mode ====================
Write-Log '=== Start ensure-flclash-gemini ==='
$popupTitle = U 'Antigravity \u542f\u52a8\u63d0\u793a'

try {
    Start-StartupUi

    # 1. Ensure FlClash proxy port 7890 is listening
    Set-StartupUiStatus (U '\u6b63\u5728\u68c0\u67e5\u4ee3\u7406\u670d\u52a1...') "$ProxyHost`:$ProxyPort"
    if (-not (Test-TcpPort -TargetHost $ProxyHost -Port $ProxyPort)) {
        Write-Log "Port $ProxyPort not listening; starting FlClash..."
        if (-not (Test-Path -LiteralPath $FlClashExe)) {
            Show-Popup ((U '\u672a\u627e\u5230 FlClash\uff1a') + $FlClashExe) -Title $popupTitle -Icon 'Error' | Out-Null
            exit 1
        }
        Set-StartupUiStatus (U '\u6b63\u5728\u542f\u52a8 FlClash \u4ee3\u7406...') (U '\u7b49\u5f85 7890 \u7aef\u53e3\u5c31\u7eea...')
        Start-FlClashDetached
        $deadline = (Get-Date).AddSeconds($WaitPortSec)
        $ready = $false
        while ((Get-Date) -lt $deadline) {
            if (Test-StartupUiCancelled) {
                Write-Log 'Startup cancelled by user while waiting for FlClash.'
                exit 2
            }
            Start-Sleep -Milliseconds 500
            if (Test-TcpPort -TargetHost $ProxyHost -Port $ProxyPort) {
                $ready = $true
                break
            }
        }
        if (-not $ready) {
            Write-Log "Timeout waiting for port $ProxyPort."
            $msg = (U 'FlClash \u4ee3\u7406\u7aef\u53e3\u672a\u5c31\u7eea\uff08') + "${WaitPortSec}" + (U '\u79d2\u8d85\u65f6\uff09\u3002') + "`n" + (U '\u8bf7\u68c0\u67e5 FlClash \u662f\u5426\u6b63\u5e38\u542f\u52a8\u540e\u91cd\u8bd5\u3002')
            Show-Popup $msg -Title $popupTitle -Icon 'Warning' | Out-Null
            exit 1
        }
        Write-Log "Port $ProxyPort is now ready."
    } else {
        Write-Log "Port $ProxyPort is already listening."
    }

    if (Test-StartupUiCancelled) {
        Write-Log 'Startup cancelled by user.'
        exit 2
    }

    # 1.5 Best-effort start agy-byom local gateway (127.0.0.1:24180); never blocks main startup
    Ensure-ByomGatewayBestEffort
    if (Test-StartupUiCancelled) {
        Write-Log 'Startup cancelled by user.'
        exit 2
    }

    # 2. Check External Controller API (127.0.0.1:9090) - allow up to 15s for post-boot FlClash startup
    Set-StartupUiStatus (U '\u6b63\u5728\u8fde\u63a5 FlClash \u63a7\u5236\u5668...') $ControllerUrl
    $ctrlReady = $false
    $ctrlUri = [System.Uri]$ControllerUrl
    for ($i = 0; $i -lt 30; $i++) {
        if (Test-StartupUiCancelled) {
            Write-Log 'Startup cancelled by user while waiting for controller.'
            exit 2
        }
        if (Test-TcpPort -TargetHost $ctrlUri.Host -Port $ctrlUri.Port -TimeoutMs 250) {
            try {
                $null = Invoke-ClashApi -Method 'GET' -Path '/version' -TimeoutSec 2
                $ctrlReady = $true
                break
            } catch {}
        }
        Start-Sleep -Milliseconds 500
    }

    if (-not $ctrlReady) {
        Write-Log "Controller API $ControllerUrl unreachable."
        if ($DryRun) { exit 0 }
        $msg = (U 'FlClash \u5916\u90e8\u63a7\u5236\u5668\uff08127.0.0.1:9090\uff09\u672a\u54cd\u5e94\uff0c\u65e0\u6cd5\u81ea\u52a8\u9009\u62e9\u8282\u70b9\u3002') + "`n`n" +
               (U '\u2022 \u70b9\u300c\u662f\u300d\uff1a\u4ecd\u5f3a\u884c\u542f\u52a8 Antigravity\uff08\u540e\u53f0\u76d1\u63a7\u4f1a\u7ee7\u7eed\u5c1d\u8bd5\u5207\u6362\uff09') + "`n" +
               (U '\u2022 \u70b9\u300c\u5426\u300d\uff1a\u53d6\u6d88\u542f\u52a8\uff0c\u5e76\u81ea\u52a8\u5f39\u51fa FlClash \u7a97\u53e3\u65b9\u4fbf\u5207\u6362\u8ba2\u9605\u6216\u66f4\u65b0\u8282\u70b9')
        $ans = Show-Popup $msg -Title $popupTitle -Buttons 'YesNo' -Icon 'Warning'
        if ($ans -eq 'Yes') { exit 0 } else {
            if (Test-Path -LiteralPath $FlClashExe) { Start-Process -FilePath $FlClashExe }
            exit 1
        }
    }

    # 3. Determine target selector group and candidate nodes
    Set-StartupUiStatus (U '\u6b63\u5728\u8bfb\u53d6\u8282\u70b9\u5217\u8868...') ''
    $info = Get-TargetGroupAndProxies
    if (-not $info.TargetGroup) {
        Write-Log 'No Selector group found.'
        exit 0
    }
    Write-Log "Mode=$($info.Mode), TargetGroup=$($info.TargetGroup), CurrentNode=$($info.CurrentNode)"

    if ($info.Candidates.Count -eq 0) {
        Write-Log "No real proxy node candidates found in group $($info.TargetGroup)."
        exit 0
    }
    Write-Log "Testing latency for $($info.Candidates.Count) candidate nodes..."

    # 4. Select lowest-ping verified Gemini node (skipping switching if -DryRun)
    if ($DryRun) {
        $delayMap = Get-NodeDelays -GroupName $info.TargetGroup -Candidates $info.Candidates
        $top = @(Sort-CandidatesByPriority -DelayMap $delayMap | Select-Object -First 5)
        Write-Log ("DryRun top prioritized: " + (($top | ForEach-Object { "$($_.Name)=$($_.Delay)ms(tier=$($_.Tier))" }) -join ', '))
        exit 0
    }

    $startupBlacklist = Load-Blacklist
    $excl = @(Get-ActiveBlacklist -BlacklistTable $startupBlacklist)
    if ($excl.Count -gt 0) {
        Write-Log ("Loaded persistent blacklist ($($excl.Count)): " + ($excl -join ', '))
    }

    if ((-not $ForceScan) -and $info.CurrentNode -and ($info.Candidates -contains $info.CurrentNode) -and ($info.CurrentNode -notmatch $DemoteNamePattern) -and ($excl -notcontains $info.CurrentNode)) {
        Set-StartupUiStatus (U '\u6b63\u5728\u6821\u9a8c\u5f53\u524d\u8282\u70b9...') $info.CurrentNode
        $curCheck = Test-GeminiNode
        if (Test-StartupUiCancelled) {
            Write-Log 'Startup cancelled by user during current node check.'
            exit 2
        }
        if ($curCheck.Ok) {
            Set-StartupUiStatus (U '\u8282\u70b9\u5c31\u7eea\uff0c\u6b63\u5728\u542f\u52a8 Antigravity...') "$($info.CurrentNode) ($($curCheck.Loc))"
            Write-Log "Fast-path: current node '$($info.CurrentNode)' already healthy (loc=$($curCheck.Loc), gl=$($curCheck.Gl), cloudcode=$($curCheck.CcCode), agy=$($curCheck.AgyCode)); skipping full scan."
            Start-Sleep -Milliseconds 300
            exit 0
        } else {
            Write-Log "Current node '$($info.CurrentNode)' unhealthy ($($curCheck.Reason)); scanning $($info.Candidates.Count) candidates..."
        }
    } elseif ($excl -contains $info.CurrentNode) {
        Write-Log "Current node '$($info.CurrentNode)' is in persistent blacklist; skipping fast-path and scanning..."
    }

    $sel = Select-NodeWithProfileFailover -TargetGroup $info.TargetGroup -Candidates $info.Candidates -PrevNode $info.CurrentNode -ExcludeNodes $excl -AllowProfileFailover $true
    if ($sel.Reason -eq 'cancelled' -or (Test-StartupUiCancelled)) {
        Write-Log 'Startup cancelled by user during node scan.'
        exit 2
    }
    if ($sel.Reason -eq 'no_reachable') {
        $prefix = if ($sel.TriedAllProfiles) { (U '\u5df2\u5c1d\u8bd5\u5168\u90e8\u8ba2\u9605\u914d\u7f6e\uff0c\u5747\u672a\u627e\u5230\u53ef\u7528\u8282\u70b9\u3002') + "`n" } else { '' }
        $msg = $prefix + (U '\u6240\u6709\u8282\u70b9\u6d4b\u901f\u5747\u5df2\u8d85\u65f6\uff0c\u5f53\u524d\u673a\u573a\u53ef\u80fd\u6682\u65f6\u4e0d\u53ef\u7528\u3002') + "`n`n" +
               (U '\u2022 \u70b9\u300c\u662f\u300d\uff1a\u4ecd\u5f3a\u884c\u542f\u52a8 Antigravity\uff08\u540e\u53f0\u76d1\u63a7\u4f1a\u7ee7\u7eed\u5c1d\u8bd5\u5207\u6362\uff09') + "`n" +
               (U '\u2022 \u70b9\u300c\u5426\u300d\uff1a\u53d6\u6d88\u542f\u52a8\uff0c\u5e76\u81ea\u52a8\u5f39\u51fa FlClash \u7a97\u53e3\u65b9\u4fbf\u5207\u6362\u8ba2\u9605\u6216\u66f4\u65b0\u8282\u70b9')
        $ans = Show-Popup $msg -Title $popupTitle -Buttons 'YesNo' -Icon 'Warning'
        if ($ans -eq 'Yes') { exit 0 } else {
            if (Test-Path -LiteralPath $FlClashExe) { Start-Process -FilePath $FlClashExe }
            exit 1
        }
    }
    if (-not $sel.Result) {
        $tried = if ($sel.TriedCount) { $sel.TriedCount } else { 0 }
        Write-Log 'No working Gemini node found among candidates.'
        $prefix = if ($sel.TriedAllProfiles) { (U '\u5df2\u5c1d\u8bd5\u5168\u90e8\u8ba2\u9605\u914d\u7f6e\uff0c\u5747\u672a\u627e\u5230\u53ef\u7528\u8282\u70b9\u3002') + "`n" } else { '' }
        $msg = $prefix + (U '\u5df2\u6d4b\u8bd5\u5ef6\u8fdf\u6700\u4f4e\u7684\u524d') + " $tried " + (U '\u4e2a\u8282\u70b9\uff0c\u5747\u672a\u901a\u8fc7 Gemini / Antigravity \u53ef\u7528\u6027\u6821\u9a8c\u3002') + "`n" +
               (U '\u65e5\u5fd7\uff1a') + $LogFile + "`n`n" +
               (U '\u2022 \u70b9\u300c\u662f\u300d\uff1a\u4ecd\u5f3a\u884c\u542f\u52a8 Antigravity\uff08\u540e\u53f0\u76d1\u63a7\u4f1a\u7ee7\u7eed\u5c1d\u8bd5\u5207\u6362\uff09') + "`n" +
               (U '\u2022 \u70b9\u300c\u5426\u300d\uff1a\u53d6\u6d88\u542f\u52a8\uff0c\u5e76\u81ea\u52a8\u5f39\u51fa FlClash \u7a97\u53e3\u65b9\u4fbf\u5207\u6362\u8ba2\u9605\u6216\u66f4\u65b0\u8282\u70b9')
        $ans = Show-Popup $msg -Title $popupTitle -Buttons 'YesNo' -Icon 'Warning'
        if ($ans -eq 'Yes') { exit 0 } else {
            if (Test-Path -LiteralPath $FlClashExe) { Start-Process -FilePath $FlClashExe }
            exit 1
        }
    }

    Start-Sleep -Milliseconds 300
} catch {
    $errMsg = $_.Exception.Message
    Write-Log "FATAL Startup error (line $($_.InvocationInfo.ScriptLineNumber)): $errMsg"
    $msg = (U 'Antigravity \u542f\u52a8\u811a\u672c\u53d1\u751f\u5f02\u5e38\uff1a') + $errMsg + "`n`n" +
           (U '\u2022 \u70b9\u300c\u662f\u300d\uff1a\u4ecd\u5f3a\u884c\u542f\u52a8 Antigravity') + "`n" +
           (U '\u2022 \u70b9\u300c\u5426\u300d\uff1a\u53d6\u6d88\u542f\u52a8')
    $ans = Show-Popup $msg -Title $popupTitle -Buttons 'YesNo' -Icon 'Error'
    if ($ans -eq 'Yes') { exit 0 } else { exit 1 }
} finally {
    Stop-StartupUi
}

exit 0
