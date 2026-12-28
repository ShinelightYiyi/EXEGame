[CmdletBinding()]
param(
    [switch]$ForceD3D11,
    [switch]$Compare,
    [ValidateRange(640,3840)][int]$Width=1280,
    [ValidateRange(360,2160)][int]$Height=720,
    [ValidateRange(30,600)][int]$TimeoutSeconds=200,
    [ValidatePattern('^[A-Za-z0-9_-]+$')][string]$Build='Signal'
)
$ErrorActionPreference='Stop'
if ($Compare -and $ForceD3D11) { throw 'Use -Compare for both runs, or -ForceD3D11 for D3D11 alone.' }
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$folder=Join-Path (Join-Path $root 'Builds') $Build
$exe=Join-Path $folder 'NeonRelay.exe'
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw "Build the Windows player first. Missing $exe" }
$logs=Join-Path $root ('Logs\Relay\Perf-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff')+'-'+[guid]::NewGuid().ToString('N').Substring(0,6))
[IO.Directory]::CreateDirectory($logs) | Out-Null
Write-Host "Performance logs in $logs"

function Read-SignalFrameReport([string]$Log,[string]$Run) {
    $lines=@(Get-Content -LiteralPath $Log -Encoding UTF8)
    $ok=@($lines | Select-String -Pattern '^PULSE_OK Solo ')
    $fail=@($lines | Select-String -Pattern '^PULSE_FAILED|^Assertion failed|^\S*Exception:|^Crash!!!')
    if ($ok.Count -ne 1 -or $fail.Count) { throw "Verification did not finish cleanly. Inspect $Log" }
    if ($lines | Select-String '^PULSE_FRAME ') { throw "PNG capture contaminated the run. Check the SignalVerifier.Snap guard and rebuild. See $Log" }
    $entry=@($lines | Select-String -Pattern '^PULSE_PERF_REPORT ')
    if ($entry.Count -ne 1) { throw "Missing unique PULSE_PERF_REPORT. Rebuild with FrameProbe. See $Log" }
    $result=($entry[0].Line -replace '^PULSE_PERF_REPORT ','') | ConvertFrom-Json
    if ($result.omitted -gt 0) { throw "Frame capacity exceeded. Inspect $Log" }
    if ($Run -eq 'D3D11' -and $result.api -ne 'Direct3D11') { throw "D3D11 request fell back to $($result.api). See $Log" }
    $total=0
    foreach ($name in @('Overall','Battle','Menu','Transition','Replay','Warmup')) {
        $group=@($result.groups | Where-Object { $_.section -eq $name })
        if ($group.Count -ne 1 -or $group[0].frames -lt 1) { throw "No valid $name samples in $Log" }
        if ($name -ne 'Overall') { $total+=$group[0].frames }
    }
    if ($total -ne $result.sampled) { throw "Bad section counts in $Log" }
    $rounds=@($lines | Select-String '^PULSE_ROUND ' | ForEach-Object { $_.Line -replace ' drops=.*$','' })
    if ($rounds.Count -ne 4) { throw "Expected four complete solo battles in $Log" }
    $result | Add-Member -MemberType NoteProperty -Name run -Value $Run
    $result | Add-Member -MemberType NoteProperty -Name rounds -Value $rounds
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $logs ($Run+'.json')) -Encoding UTF8
    return $result
}

function Invoke-SignalFrameRun([string]$Run) {
    $log=Join-Path $logs ($Run+'.log')
    $arguments="-signalVerify -signalPerf -screen-fullscreen 0 -screen-width $Width -screen-height $Height -logFile ""$log"""
    if ($Run -eq 'D3D11') { $arguments+=' -force-d3d11' }
    Write-Host "Starting $Run at $Width x $Height"
    $player=Start-Process -FilePath $exe -WorkingDirectory $folder -ArgumentList $arguments -WindowStyle Hidden -PassThru
    try {
        if (!$player.WaitForExit($TimeoutSeconds*1000)) {
            # Only the child launched above belongs to this measurement.
            if (!$player.HasExited) { $player.Kill(); $null=$player.WaitForExit(5000) }
            throw "Timed out after $TimeoutSeconds seconds. Inspect $log"
        }
        if ($player.ExitCode -ne 0) { throw "Player returned $($player.ExitCode). Inspect $log" }
        Read-SignalFrameReport -Log $log -Run $Run
    }
    finally { $player.Dispose() }
}

function Format-SignalMetric($Value) {
    if ($null -eq $Value -or $Value -lt 0) { return 'n/a' }
    return $Value
}

$requests=if ($Compare) { @('Default','D3D11') } elseif ($ForceD3D11) { 'D3D11' } else { 'Default' }
$reports=@(foreach ($run in $requests) { Invoke-SignalFrameRun -Run $run })
if ($Compare) {
    if (($reports[0].rounds -join '|') -cne ($reports[1].rounds -join '|')) {
        throw "Different battle outcomes. Discard this comparison. Inspect $logs"
    }
    if ($reports[0].api -eq $reports[1].api) { Write-Warning "Both runs used $($reports[0].api). This is a repeat, not a backend comparison." }
    if ($reports[0].width -ne $reports[1].width -or $reports[0].height -ne $reports[1].height) {
        throw "Different output sizes. Discard this comparison. Inspect $logs"
    }
}
$rows=foreach ($r in $reports) {
    Write-Host "$($r.run) $($r.api) $($r.width)x$($r.height) target=$($r.targetFps) vsync=$($r.vSync) gc0=$($r.gc0) allocations=$($r.allocationSource) heap=$($r.heapSource) GPU.p95ms=$(Format-SignalMetric $r.gpuP95Ms)"
    foreach ($g in $r.groups) {
        [pscustomobject]@{
            Run=$r.run; Api=$r.api; Section=$g.section; Frames=$g.frames
            Fps=$g.fps; Slow1Fps=$g.slow1Fps; P50ms=$g.p50Ms; P95ms=$g.p95Ms; P99ms=$g.p99Ms; MaxMs=$g.maxMs
            Over16_67=$g.over16_67; Over33_33=$g.over33_33; Over50=$g.over50; Over100=$g.over100
            AllocationSource=$r.allocationSource; MeanBytes=Format-SignalMetric $g.allocMeanB
            P95Bytes=Format-SignalMetric $g.allocP95B; MainP95ms=Format-SignalMetric $g.mainP95Ms
            HeapMeanB=Format-SignalMetric $g.heapMeanB; HeapP95B=Format-SignalMetric $g.heapP95B
            RenderP95ms=Format-SignalMetric $g.renderP95Ms
        }
    }
}
$csvOptions=@{}
if ($PSVersionTable.PSVersion.Major -lt 6) { $csvOptions['NoTypeInformation']=$true }
$rows | Export-Csv -LiteralPath (Join-Path $logs 'Summary.csv') -Encoding UTF8 @csvOptions
$rows | Format-Table Run,Section,Frames,Fps,Slow1Fps,P95ms,P99ms,Over50,MeanBytes,HeapMeanB,MainP95ms,RenderP95ms -AutoSize
Write-Output "PULSE_PERF_OK $logs"
