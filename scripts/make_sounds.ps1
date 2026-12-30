# 星光提示音合成器：三只 .wav（音乐盒风格）
Add-Type -AssemblyName System.Drawing

$outDir = Join-Path $env:USERPROFILE '.gemini\config\plugins\antigravity-pet\pets\starry-catgirl\sounds'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$rate = 44100

function Write-Wav([string]$path, [double[][]]$notes) {
    # notes: @(freq, startSec, durSec, volume)
    $totalSec = 0.0
    foreach ($n in $notes) { $end = $n[1] + $n[2]; if ($end -gt $totalSec) { $totalSec = $end } }
    $totalSec += 0.08
    $total = [int]($rate * $totalSec)
    $samples = New-Object 'double[]' $total

    foreach ($n in $notes) {
        $freq = $n[0]; $start = [int]($rate * $n[1]); $len = [int]($rate * $n[2]); $vol = $n[3]
        for ($i = 0; $i -lt $len -and ($start + $i) -lt $total; $i++) {
            $t = $i / $rate
            $env = [math]::Exp(-4.2 * $t) * (1 - [math]::Exp(-180 * $t))  # 快起音 + 平滑衰减
            # 基音 + 轻泛音（音乐盒质感）
            $v = [math]::Sin(2 * [math]::PI * $freq * $t) * 0.72 + [math]::Sin(2 * [math]::PI * $freq * 2 * $t) * 0.16 + [math]::Sin(2 * [math]::PI * $freq * 3 * $t) * 0.06
            $samples[$start + $i] += $v * $env * $vol
        }
    }

    # 16bit PCM WAV
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    $bw.Write([System.Text.Encoding]::ASCII.GetBytes("RIFF"))
    $bw.Write([UInt32](36 + $total * 2))
    $bw.Write([System.Text.Encoding]::ASCII.GetBytes("WAVE"))
    $bw.Write([System.Text.Encoding]::ASCII.GetBytes("fmt "))
    $bw.Write([UInt32]16); $bw.Write([UInt16]1); $bw.Write([UInt16]1)
    $bw.Write([UInt32]$rate); $bw.Write([UInt32]($rate * 2)); $bw.Write([UInt16]2); $bw.Write([UInt16]16)
    $bw.Write([System.Text.Encoding]::ASCII.GetBytes("data"))
    $bw.Write([UInt32]($total * 2))
    for ($i = 0; $i -lt $total; $i++) {
        $v = $samples[$i]
        if ($v -gt 1) { $v = 1 } elseif ($v -lt -1) { $v = -1 }
        $bw.Write([Int16]([int]($v * 32000)))
    }
    $bw.Flush()
    [System.IO.File]::WriteAllBytes($path, $ms.ToArray())
    $bw.Close(); $ms.Dispose()
    Write-Output ("written: " + $path + " (" + (Get-Item $path).Length + " bytes)")
}

# ready：上行琶音（C6 E6 G6 C7）
$ready = @(
    @(1046.5, 0.00, 0.30, 0.55),
    @(1318.5, 0.09, 0.30, 0.50),
    @(1568.0, 0.18, 0.30, 0.50),
    @(2093.0, 0.27, 0.34, 0.58)
)
Write-Wav "$outDir\ready.wav" $ready

# needs_input：叮-咚（G5 -> C6）
$ask = @(
    @(784.0, 0.00, 0.16, 0.55),
    @(1046.5, 0.13, 0.22, 0.60)
)
Write-Wav "$outDir\needs_input.wav" $ask

# blocked：下行双音（E5 -> C5）
$blk = @(
    @(659.0, 0.00, 0.16, 0.50),
    @(523.0, 0.13, 0.24, 0.55)
)
Write-Wav "$outDir\blocked.wav" $blk
