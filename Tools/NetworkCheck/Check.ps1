param(
    [string]$EditorData = 'E:\Unity data\6000.0.28.6\Editor\Data'
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$out = Join-Path $root 'Logs\NetworkCheck'
$dotnet = Join-Path $EditorData 'NetCoreRuntime\dotnet.exe'
$compiler = Join-Path $EditorData 'DotNetSdkRoslyn\csc.dll'
$mono = Join-Path $EditorData 'MonoBleedingEdge\bin\mono.exe'
$ref = Join-Path $EditorData 'MonoBleedingEdge\lib\mono\4.8-api'
foreach ($item in @($dotnet, $compiler, $mono, $ref)) {
    if (!(Test-Path -LiteralPath $item)) { throw "Missing $item. Supply -EditorData with a Unity Editor\Data folder." }
}
[IO.Directory]::CreateDirectory($out) | Out-Null
$shared = @('/nologo','/noconfig','/nostdlib+','/langversion:9.0','/warnaserror+','/optimize+','/utf8output')
foreach ($name in @('mscorlib.dll','System.dll','System.Core.dll','System.Security.dll')) {
    $shared += '/reference:' + (Join-Path $ref $name)
}
$src = @(Get-ChildItem -LiteralPath (Join-Path $root 'Assets\Game\Network') -File -Filter '*.cs' | Select-Object -ExpandProperty FullName)
$lib = Join-Path $out 'Neon.Network.dll'
$exe = Join-Path $out 'NetworkCheck.exe'
& $dotnet $compiler @shared '/target:library' "/out:$lib" @src
if ($LASTEXITCODE -ne 0) { throw 'Network assembly compile failed' }
& $dotnet $compiler @shared '/target:exe' "/reference:$lib" "/out:$exe" (Join-Path $PSScriptRoot 'NetworkCheck.cs')
if ($LASTEXITCODE -ne 0) { throw 'Loopback check compile failed' }
& $mono $exe
if ($LASTEXITCODE -ne 0) { throw "Loopback check failed ($LASTEXITCODE)" }
