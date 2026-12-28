[CmdletBinding()]
param(
    [ValidateRange(1024,65535)][int]$Port=29653,
    [ValidateRange(640,3840)][int]$Width=960,
    [ValidateRange(360,2160)][int]$Height=540,
    [ValidatePattern('^[A-Za-z0-9_-]+$')][string]$Build='Signal'
)
$ErrorActionPreference='Stop'
if ($Port -in @(28625,29651)) { throw 'Choose a dedicated local probe port, for example 29653.' }

$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$folder=Join-Path (Join-Path $root 'Builds') $Build
$exe=Join-Path $folder 'NeonRelay.exe'
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw "Build the Signal Windows player first. Missing $exe" }
$logs=Join-Path $root ('Logs\Relay\Probe-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff')+'-'+[guid]::NewGuid().ToString('N').Substring(0,6))
[IO.Directory]::CreateDirectory($logs) | Out-Null
Write-Host "Relay probe logs in $logs"

function Start-RelayProbePlayer([string]$Role) {
    $file=Join-Path $logs ($Role+'.log')
    $window="-screen-fullscreen 0 -screen-width $Width -screen-height $Height"
    $line="-signalProbe$Role -signalProbePort $Port $window -logFile ""$file"""
    $process=Start-Process -FilePath $exe -WorkingDirectory $folder -ArgumentList $line -PassThru -WindowStyle Hidden
    [pscustomobject]@{Process=$process;Log=$file;Role=$Role}
}

function Get-RelayProbeLog($Player) {
    if (Test-Path -LiteralPath $Player.Log -PathType Leaf) {
        Get-Content -LiteralPath $Player.Log -Encoding UTF8
    }
}

function Assert-RelayProbePlayer($Player) {
    $lines=@(Get-RelayProbeLog $Player)
    $failure=@($lines | Select-String -Pattern '^PULSE_PROBE_FAILED |^\S*Exception:|^Assertion failed|^Crash!!!')
    $ok=@($lines | Select-String -Pattern ('^PULSE_PROBE_OK '+$Player.Role+' rounds=4 matches=2 reviews=2\s*$'))
    if ($Player.Process.ExitCode -ne 0 -or $failure.Count -ne 0 -or $ok.Count -ne 1) {
        $context=($lines | Select-String -Pattern '^PULSE_PROBE_|^\S*Exception:' | Select-Object -Last 4) -join ' / '
        throw "$($Player.Role) exited with $($Player.Process.ExitCode). $context See $($Player.Log)"
    }
    Write-Host $ok[0].Line
    $lines
}

$players=@()
$clock=[Diagnostics.Stopwatch]::StartNew()
try {
    $left=Start-RelayProbePlayer 'Host'
    $players+=$left
    # Wait for the actual bind, never open an extra TCP connection to check readiness.
    while (!(Get-RelayProbeLog $left | Select-String -Pattern '^PULSE_PROBE_LISTENING\s*$')) {
        if ($left.Process.HasExited) { Assert-RelayProbePlayer $left | Out-Null; throw 'Host exited before listening.' }
        if ($clock.Elapsed.TotalSeconds -gt 35) { throw "Host failed to enter its loopback lobby. Check the player build and $($left.Log)" }
        Start-Sleep -Milliseconds 250
    }

    $right=Start-RelayProbePlayer 'Join'
    $players+=$right
    while (!$left.Process.HasExited -or !$right.Process.HasExited) {
        foreach ($item in $players) {
            if ($item.Process.HasExited -and $item.Process.ExitCode -ne 0) {
                Assert-RelayProbePlayer $item | Out-Null
            }
        }
        if ($clock.Elapsed.TotalSeconds -gt 210) {
            foreach ($item in $players) {
                Get-RelayProbeLog $item | Select-String -Pattern '^PULSE_PROBE_' | Select-Object -Last 4 | Write-Host
            }
            throw "Probe timed out. See $logs"
        }
        Start-Sleep -Milliseconds 300
    }

    $a=@(Assert-RelayProbePlayer $left)
    $b=@(Assert-RelayProbePlayer $right)
    $expected=[ordered]@{FROZEN=1;RESTORED=1;ROUND=4;RESULT=2;REPLAY=2;REMATCH=1}
    foreach ($tag in $expected.Keys) {
        $prefix='PULSE_PROBE_'+$tag+' '
        $first=@($a | Where-Object { $_.StartsWith($prefix) })
        $second=@($b | Where-Object { $_.StartsWith($prefix) })
        if ($first.Count -ne $expected[$tag] -or $second.Count -ne $expected[$tag] -or
            ($first -join '|') -cne ($second -join '|')) {
            throw "Host and Join disagree on $tag. See $logs"
        }
        $first | ForEach-Object { Write-Host $_ }
    }
    if (@($a | Select-String '^PULSE_PROBE_CUT ').Count -ne 0 -or
        @($b | Select-String '^PULSE_PROBE_CUT ').Count -ne 1 -or
        @($a | Select-String '^PULSE_PROBE_VOTE Host').Count -ne 1 -or
        @($b | Select-String '^PULSE_PROBE_VOTE Join').Count -ne 1) {
        throw "Expected one guest interruption and one vote per seat. See $logs"
    }
    Write-Output "PULSE_PROBE_OK Both 4 rounds, 2 match results, 2 reviews, recovery and rematch agree. Logs in $logs"
}
finally {
    # Only release the exact two child processes started above. Never look up players by title or image name.
    foreach ($item in $players) {
        if (!$item.Process.HasExited) {
            Stop-Process -InputObject $item.Process -Force -ErrorAction SilentlyContinue
        }
        $item.Process.Dispose()
    }
}
