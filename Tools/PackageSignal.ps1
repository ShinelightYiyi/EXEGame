param(
    [ValidatePattern('^[A-Za-z0-9_-]+$')][string]$Release = 'Signal',
    [ValidatePattern('^[A-Za-z0-9_-]+$')][string]$Build = 'Signal'
)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$player=Join-Path (Join-Path $root 'Builds') $Build
$dest=Join-Path $root ("Builds\NeonRelay-"+$Release+"-Windows-x64.zip")
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$include=@('NeonRelay.exe','UnityPlayer.dll','UnityCrashHandler64.exe','D3D12','MonoBleedingEdge','NeonRelay_Data')
$source=[ordered]@{}
foreach($item in $include){
    $file=Get-Item -LiteralPath (Join-Path $player $item)
    if($file.PSIsContainer){
        foreach($child in Get-ChildItem -LiteralPath $file.FullName -File -Recurse) {
            $key=$child.FullName.Substring($player.Length+1).Replace('\','/')
            if($key -notmatch 'DoNotShip|Verification|\.pdb$'){$source[$key]=$child.FullName}
        }
    }else{$source[$item]=$file.FullName}
}
$source['Guide.txt']=Join-Path $root 'Docs\Quickstart.txt'
if (Test-Path -LiteralPath $dest) { throw "Archive already exists, use a new -Release tag: $dest" }
$zip=[IO.Compression.ZipFile]::Open($dest,[IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($key in $source.Keys) {
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$source[$key],$key,[IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
} finally { $zip.Dispose() }
$check=[IO.Compression.ZipFile]::OpenRead($dest)
$sha=[Security.Cryptography.SHA256]::Create()
try {
    if($check.Entries.Count -ne $source.Count){throw 'Incomplete archive'}
    foreach($entry in $check.Entries){
        $stream=$entry.Open()
        try { $actual=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') }
        finally { $stream.Dispose() }
        if($actual -ne (Get-FileHash -LiteralPath $source[$entry.FullName] -Algorithm SHA256).Hash){throw "Bad entry $($entry.FullName)"}
    }
} finally {$sha.Dispose();$check.Dispose()}
Write-Output ("VERIFIED {0} entries, {1} bytes" -f $source.Count,(Get-Item -LiteralPath $dest).Length)
Get-FileHash -LiteralPath $dest -Algorithm SHA256 | Format-List
