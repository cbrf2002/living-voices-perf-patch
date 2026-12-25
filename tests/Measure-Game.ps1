param(
    [Parameter(Mandatory)] [string] $IsolatedRoot,
    [Parameter(Mandatory)] [ValidateSet('baseline','indexed','fresh','rollback')] [string] $Mode,
    [ValidateRange(5,600)] [int] $Seconds = 120,
    [ValidateRange(1024,65535)] [int] $Port = 46719,
    [switch] $Render
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $IsolatedRoot).Path
$profile = Join-Path $root $Mode
$release = Join-Path $root 'release'
$game = Join-Path $root 'steamapps/common/Kenshi'
$log = Join-Path $release 'log.txt'
$baseCfg = Join-Path $game 'data/mods.cfg'
$cfg = if ($Mode -eq 'rollback') { $baseCfg } else { Join-Path $root 'with-hotfix.cfg' }
$slot = if ($Mode -eq 'rollback') { 'LVPerfRoundTrip' } else { 'Benchmark' }
$save = Join-Path $profile "save/$slot"

if (-not (Test-Path -LiteralPath $profile -PathType Container) -or
    -not (Test-Path -LiteralPath $cfg -PathType Leaf) -or
    ($Mode -ne 'fresh' -and -not (Test-Path -LiteralPath $save -PathType Container))) {
    throw 'The isolated game configuration or save copy is missing.'
}

function Read-GameLog {
    if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log }
}

function Invoke-Control([string] $command) {
    $client = [Net.Sockets.TcpClient]::new([Net.Sockets.AddressFamily]::InterNetwork)
    try {
        $client.Connect([Net.IPAddress]::Loopback, $Port)
        $stream = $client.GetStream()
        $stream.ReadTimeout = 20000
        $bytes = [Text.Encoding]::UTF8.GetBytes("1 $command`n")
        $stream.Write($bytes)
        $reader = [IO.StreamReader]::new($stream)
        while ($null -ne ($line = $reader.ReadLine())) {
            $reply = ConvertFrom-Json -InputObject $line
            if ($reply.id -ne 1) { continue }
            if (-not $reply.ok) { throw "$command failed: $line" }
            return $reply
        }
        throw "No reply to $command."
    } finally { $client.Dispose() }
}

function Wait-ForWorld {
    $limit = [DateTime]::UtcNow.AddSeconds(120)
    while ([DateTime]::UtcNow -lt $limit -and -not $proc.HasExited) {
        try {
            $reply = Invoke-Control 'state'
            if ($reply.data.screen -eq 'world') { return }
        } catch { Write-Verbose $_ }
        Start-Sleep -Seconds 1
    }
    throw 'Meitou did not expose a loaded world on the local control channel.'
}

$firstLine = @(Read-GameLog).Count
$start = [Diagnostics.ProcessStartInfo]::new((Join-Path $release 'MeitouClient.exe'))
$start.WorkingDirectory = $profile
$start.CreateNoWindow = $true
$start.UseShellExecute = $false
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true
$start.Environment['KENSHI_PATH'] = $game
$start.Environment['MEITOU_DATA_DIR'] = $profile
$start.Environment['LIVING_VOICES_PERF_PROFILE'] = if ($Mode -eq 'rollback') { '' } elseif ($Mode -eq 'fresh') { 'indexed' } else { $Mode }
$renderer = if ($Render) { '--headless' } else { '--no-gpu' }
$arguments = @($renderer, '--no-steam-online', '--log-spikes', '--mods-cfg', $cfg, '--control-port', "$Port")
$arguments += if ($Mode -eq 'fresh') { @('--new-game', 'Wanderer') } else { @('--load', $save) }
foreach ($argument in $arguments) { $start.ArgumentList.Add($argument) }

$proc = [Diagnostics.Process]::Start($start)
$stdout = $proc.StandardOutput.ReadToEndAsync()
$stderr = $proc.StandardError.ReadToEndAsync()
try {
    Wait-ForWorld
    if ($Mode -in 'baseline','indexed') {
        foreach ($speed in 0,1,2,6) {
            $null = Invoke-Control "speed $speed"
            Start-Sleep -Seconds 5
            $before = (Invoke-Control 'observe --brief').data
            if ($before.speed -ne $speed) { throw "Requested $speed but got $($before.speed)." }
            $offset = @(Read-GameLog).Count
            Start-Sleep -Seconds $Seconds
            $after = (Invoke-Control 'observe --brief').data
            $rows = @(Read-GameLog | Select-Object -Skip $offset)
            $rows | Set-Content -LiteralPath (Join-Path $profile "speed-$speed.log")
            [pscustomobject]@{
                Mode=$Mode; Speed=$speed; Seconds=$Seconds; StartTick=$before.tick; EndTick=$after.tick;
                ViewSamples=@($rows | Select-String -SimpleMatch ' BuildView ms=').Count
            } | ConvertTo-Json -Compress
        }
    }

    $null = Invoke-Control 'pause'
    if ($Mode -eq 'indexed') {
        $null = Invoke-Control 'quicksave LVPerfRoundTrip'
        $sidecar = Join-Path $profile 'save/LVPerfRoundTrip/meitou-mods/living_voices.dat'
        $deadline = [DateTime]::UtcNow.AddSeconds(50)
        while (-not (Test-Path -LiteralPath $sidecar) -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Seconds 1 }
        if (-not (Test-Path -LiteralPath $sidecar)) { throw 'The round-trip Living Voices sidecar was not saved.' }
        $null = Invoke-Control 'quickload LVPerfRoundTrip'
        Start-Sleep -Seconds 3
        Wait-ForWorld
    }
    if ($Mode -in 'fresh','rollback') { $null = Invoke-Control 'step 360' }
    $null = Invoke-Control 'quit'
    if (-not $proc.WaitForExit(30000)) { throw 'Meitou failed to close after the quit request.' }
    if ($proc.ExitCode) { throw "Meitou exited with status $($proc.ExitCode)." }
} finally {
    if (-not $proc.HasExited) { $proc.Kill(); $proc.WaitForExit() }
    $stdout.GetAwaiter().GetResult() | Set-Content -LiteralPath (Join-Path $profile 'run.stdout')
    $stderr.GetAwaiter().GetResult() | Set-Content -LiteralPath (Join-Path $profile 'run.stderr')
    Read-GameLog | Select-Object -Skip $firstLine | Set-Content -LiteralPath (Join-Path $profile 'run.log')
    $proc.Dispose()
}
