param(
    [string]$EditorData='E:\Unity data\6000.0.28.6\Editor\Data',
    [string]$ProjectRoot='',
    [ValidateRange(1,20000000)][int]$StartSeed=1,
    [ValidateRange(1,512)][int]$Count=36
)
$ErrorActionPreference='Stop'
$workspace=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if (!$ProjectRoot) { $ProjectRoot=$workspace }
$root=(Resolve-Path -LiteralPath $ProjectRoot).Path
$out=Join-Path $workspace 'Logs\ComboCheck'
$game=Join-Path $root 'Assets\Game'
$dotnet=Join-Path $EditorData 'NetCoreRuntime\dotnet.exe'
$csc=Join-Path $EditorData 'DotNetSdkRoslyn\csc.dll'
$shared=Join-Path $EditorData 'NetCoreRuntime\shared\Microsoft.NETCore.App'
foreach ($path in @($dotnet,$csc,$shared)) {
    if (!(Test-Path -LiteralPath $path)) { throw "Missing $path. Supply -EditorData with the Editor\Data folder." }
}
$fx=Get-ChildItem -LiteralPath $shared -Directory | Where-Object { $_.Name -match '^\d+\.\d+\.\d+$' } |
    Sort-Object -Property @{Expression={ [version]$_.Name };Descending=$true} | Select-Object -First 1
if (!$fx) { throw "No .NET runtime under $shared" }

# Feed the same production files directly to Roslyn. Only asset types are stubbed.
$files=@(
    (Join-Path $root 'Tools\NetworkCheck\CheckTypes.cs'),
    (Join-Path $PSScriptRoot 'ComboCheck.cs'),
    (Join-Path $game 'Model\Board.cs')
)
foreach ($file in @('CombatBook','SignalRules','SignalDefaults','SignalDeck')) {
    $files+=Join-Path $game "Data\$file.cs"
}
foreach ($file in @('Fight','Fighter','Actions','EnemySteps','Impact','Duel','Pilot','ActionTiming','ComboReadout')) {
    $files+=Join-Path $game "Model\Pulse\$file.cs"
}
foreach ($file in $files) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing $file. Check -ProjectRoot." }
}
[void][IO.Directory]::CreateDirectory($out)
$program=Join-Path $out 'ComboCheck.dll'
$compile=@('/nologo','/noconfig','/nostdlib+','/langversion:9.0','/target:exe','/warnaserror+','/optimize+','/parallel-','/utf8output',"/out:$program")
foreach ($lib in @('System.Private.CoreLib','System.Runtime','System.Collections','System.Console','System.Linq','System.IO.FileSystem')) {
    $compile+='/reference:'+(Join-Path $fx.FullName "$lib.dll")
}
& $dotnet $csc @compile @files
if ($LASTEXITCODE -ne 0) { throw "ComboCheck compile failed ($LASTEXITCODE)" }
$config='{"runtimeOptions":{"framework":{"name":"Microsoft.NETCore.App","version":"'+$fx.Name+'"}}}'
[IO.File]::WriteAllText((Join-Path $out 'ComboCheck.runtimeconfig.json'),$config,[Text.Encoding]::ASCII)
& $dotnet $program $out $StartSeed $Count
if ($LASTEXITCODE -ne 0) { throw "ComboCheck failed ($LASTEXITCODE). See $out\Summary.md and $out\Cases.csv." }
Write-Output (Join-Path $out 'Summary.md')
