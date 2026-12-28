param(
    [ValidateSet('All','Duel','Local','Verify','Loss','Risk','Jobs','Cpu','Keys','Frames','Setup','Lab','Reading')]
    [string]$Mode='All',
    [ValidateRange(640,3840)][int]$Width=1280,
    [ValidateRange(360,2160)][int]$Height=720,
    [ValidatePattern('^[A-Za-z0-9_-]+$')][string]$Build='Signal'
)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$folder=Join-Path (Join-Path $root 'Builds') $Build
$exe=Join-Path $folder 'NeonRelay.exe'
if(!(Test-Path -LiteralPath $exe)){throw 'Build the Windows player first.'}
$logs=Join-Path $root ('Logs\Relay\Smoke-'+(Get-Date -Format 'yyyyMMdd-HHmmss'))
[IO.Directory]::CreateDirectory($logs) | Out-Null
function Start-RelayCheck([string]$scenario) {
    $file=Join-Path $logs ($scenario+'.log')
    $argList="-signal$scenario -screen-width $Width -screen-height $Height -screen-fullscreen 0 -logFile ""$file"""
    $proc=Start-Process -FilePath $exe -WorkingDirectory $folder -ArgumentList $argList -PassThru -WindowStyle Hidden
    [pscustomobject]@{Process=$proc;Log=$file;Scenario=$scenario}
}
function Confirm-RelayCheck($check){
    $proc=$check.Process
    if(!$proc.WaitForExit(190000)){throw "Timed out. Inspect $($check.Log)"}
    $record=Get-Content -LiteralPath $check.Log -Encoding UTF8
    $ok=$record | Select-String '^PULSE_OK '
    if($proc.ExitCode -ne 0 -or !$ok -or ($record | Select-String '^PULSE_FAILED|^[^ ]*Exception:')){
        throw "Player check failed. Inspect $($check.Log)"
    }
    Write-Host $ok.Line
    return ($record | Select-String '^PULSE_ROUND ' | ForEach-Object {$_.Line -replace ' drops=.*$',''})
}
foreach($test in @('Keys','Frames','Setup','Lab','Reading','Verify','Loss','Risk','Jobs','Local','Cpu')){
    if($Mode -in @($test,'All')){
        $item=Start-RelayCheck $test
        Confirm-RelayCheck $item
    }
}
if($Mode -in @('Duel','All')){
    $left=Start-RelayCheck 'Host'
    Start-Sleep -Milliseconds 800
    $right=Start-RelayCheck 'Join'
    $a=@(Confirm-RelayCheck $left)
    $b=@(Confirm-RelayCheck $right)
    if($a.Count -ne 2 -or $b.Count -ne 2 -or ($a -join '|') -ne ($b -join '|')){
        throw "Round states disagree. Inspect logs at $logs"
    }
    Write-Host 'Two processes agreed on ticks, health, damage and winners.'
    $a
}
Write-Output "Logs: $logs"
