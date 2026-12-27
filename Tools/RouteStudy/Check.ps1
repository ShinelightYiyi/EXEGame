#requires -Version 7.2
param(
    [ValidateRange(1,20000000)][int]$StartSeed=1,
    [ValidateRange(1,512)][int]$Count=64,
    [switch]$Detail
)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$game=Join-Path $root 'Assets\Game'
# PowerShell includes Roslyn. Compile and run in memory, without loading Unity or writing a binary.
$fx=[AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split(';') | Where-Object { $_ }
[Microsoft.CodeAnalysis.MetadataReference[]]$refs=$fx | ForEach-Object {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_)
}
$files=@(
    (Join-Path $PSScriptRoot 'Study.cs'),
    (Join-Path $root 'Tools\NetworkCheck\CheckTypes.cs'),
    (Join-Path $game 'Model\Board.cs')
)
foreach($name in @('CombatBook','SignalDeck','SignalRules','SignalDefaults')) {
    $files+=Join-Path $game "Data\$name.cs"
}
$files+=(Get-ChildItem -LiteralPath "$game\Model\Pulse" -File -Filter '*.cs').FullName
$parse=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp9)
[Microsoft.CodeAnalysis.SyntaxTree[]]$trees=$files | ForEach-Object {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_),$parse,$_)
}
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$opt=$opt.WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).WithConcurrentBuild($false)
$assembly=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('RouteStudy',$trees,$refs,$opt)
$buffer=[IO.MemoryStream]::new()
try {
    $result=$assembly.Emit($buffer)
    if(!$result.Success) {
        $result.Diagnostics | Where-Object Severity -eq 'Error' | ForEach-Object { Write-Warning $_.ToString() }
        throw 'Compilation failed.'
    }
    $dll=[Reflection.Assembly]::Load($buffer.ToArray())
} finally {
    $buffer.Dispose()
}
$dll.GetType('RouteStudy').GetMethod('Run').Invoke($null,@($StartSeed,$Count,$Detail.IsPresent))
