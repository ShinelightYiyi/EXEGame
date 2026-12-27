param(
    [ValidateRange(1,2048)][int]$Count = 64,
    [ValidateRange(1,2000000000)][int]$StartSeed = 1,
    [switch]$RiftOnly,
    [switch]$Curve,
    [switch]$Historical,
    [ValidateRange(1,2000000000)][int]$ValidationSeed = 1001,
    [string]$EditorData = 'E:\Unity data\6000.0.28.6\Editor\Data'
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$out = Join-Path $root 'Logs\BalanceCheck'
if ($Curve -and ($RiftOnly -or $Historical)) { throw 'Run -Curve separately from -RiftOnly and -Historical.' }
if ($Curve) {
    $out = Join-Path $out 'Curve'
    if ($StartSeed -ne 1 -or $Count -ne 64) { $out = Join-Path $out "$StartSeed-$Count" }
}
if ($Historical -and $RiftOnly) { throw '-RiftOnly already includes both release timings. Run -Historical separately.' }
if ($Historical) { $out = Join-Path $out 'Historical' }
$game = Join-Path $root 'Assets\Game'
$dotnet = Join-Path $EditorData 'NetCoreRuntime\dotnet.exe'
$csc = Join-Path $EditorData 'DotNetSdkRoslyn\csc.dll'
$shared = Join-Path $EditorData 'NetCoreRuntime\shared\Microsoft.NETCore.App'
foreach ($path in @($dotnet, $csc, $shared)) {
    if (!(Test-Path -LiteralPath $path)) { throw "Missing $path. Supply -EditorData with your Unity Editor\Data folder." }
}
$fx = Get-ChildItem -LiteralPath $shared -Directory | Where-Object { $_.Name -match '^\d+\.\d+\.\d+$' } |
    Sort-Object -Property @{Expression={ [version]$_.Name };Descending=$true} | Select-Object -First 1
if (!$fx) { throw "No .NET runtime under $shared" }
[void][IO.Directory]::CreateDirectory($out)
$program = Join-Path $out 'BalanceCheck.dll'
$compile = @('/nologo', '/noconfig', '/nostdlib+', '/langversion:9.0', '/target:exe', '/warnaserror+', '/optimize+', '/utf8output', "/out:$program")
foreach ($file in @('System.Private.CoreLib','System.Runtime','System.Collections','System.Console','System.Linq','System.IO.FileSystem')) {
    $compile += '/reference:' + (Join-Path $fx.FullName "$file.dll")
}
$files = @(
    (Join-Path $root 'Tools\NetworkCheck\CheckTypes.cs'),
    (Join-Path $PSScriptRoot 'Bench.cs'),
    (Join-Path $PSScriptRoot 'RiftStudy.cs'),
    (Join-Path $PSScriptRoot 'CurveStudy.cs'),
    (Join-Path $game 'Data\CombatBook.cs'),
    (Join-Path $game 'Data\SignalRules.cs'),
    (Join-Path $game 'Data\SignalDefaults.cs'),
    (Join-Path $game 'Data\SignalDeck.cs'),
    (Join-Path $game 'Model\Board.cs')
)
foreach ($file in @('Fight','Fighter','Actions','EnemySteps','Impact','Duel','Journey','UpgradeTempo','Pilot')) {
    $files += Join-Path $game "Model\Pulse\$file.cs"
}
& $dotnet $csc @compile @files
if ($LASTEXITCODE -ne 0) { throw "Balance check compile failed ($LASTEXITCODE)" }
$config = '{"runtimeOptions":{"framework":{"name":"Microsoft.NETCore.App","version":"' + $fx.Name + '"}}}'
[IO.File]::WriteAllText((Join-Path $out 'BalanceCheck.runtimeconfig.json'), $config, [Text.Encoding]::ASCII)
if ($Curve) {
    & $dotnet $program $out $StartSeed $Count 'curve'
} elseif ($RiftOnly) {
    & $dotnet $program $out $StartSeed $Count $ValidationSeed
} elseif ($Historical) {
    & $dotnet $program $out $StartSeed $Count 'historical'
} else {
    & $dotnet $program $out $StartSeed $Count
}
if ($LASTEXITCODE -ne 0) { throw "Balance check failed ($LASTEXITCODE)" }
if ($Curve) {
    Write-Output (Join-Path $out 'Curve.md')
} elseif ($RiftOnly) {
    Write-Output (Join-Path $out 'Rift.md')
    Write-Output (Join-Path $out 'Confirmation\Rift.md')
} else {
    Write-Output (Join-Path $out 'Summary.md')
}
