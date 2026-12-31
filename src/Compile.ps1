# All public build scripts run this in a child scope. Keep the observer independent of rendering.
param(
    [Parameter(Mandatory)][string]$Name,
    [string]$OutputName=$Name,
    [string]$Entry,
    [string[]]$Sources=@(),
    [switch]$Composition,
    [switch]$Desktop,
    [switch]$Observer,
    [switch]$Export,
    [string]$Reference
)
$ErrorActionPreference='Stop'
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$libs=@('mscorlib','System','System.Core','System.Drawing','System.Windows.Forms')
$inputs=@()
if ($Composition -or $Desktop) {
    $libs+='System.Runtime','System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime','System.Numerics','System.Numerics.Vectors'
    # Desktop E uses the shared Probe partial class. Round12 also implements --round13.
    $inputs+='GlassProbe','Effects','Round3','Round4','Round5','Round6','Round7','Round8','Round9','Round10','Round11','Round12','Round14','Round15','Round16'
}
if ($Desktop) { $inputs+='DesktopLens','Preview','LensPerformance' }
if ($Observer) { $libs+='WPF\UIAutomationClient','WPF\UIAutomationTypes','WPF\WindowsBase' }
if ($Export) { $inputs+='Preview','CursorCatalog','GlassSet','CursorExport' }
$inputs+=$Sources
[Microsoft.CodeAnalysis.MetadataReference[]]$refs = @(
    foreach ($lib in $libs) { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$fx\$lib.dll") }
    if ($Composition -or $Desktop) {
        foreach ($lib in 'Windows.Foundation','Windows.UI','Windows.Graphics','Windows.System','Windows.ApplicationModel') {
            [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$env:windir\System32\WinMetadata\$lib.winmd")
        }
    }
)
[Microsoft.CodeAnalysis.SyntaxTree[]]$trees = foreach ($unit in $inputs) {
    $path=Join-Path $PSScriptRoot "$unit.cs"
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
}
$kind=if($Export){[Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication}else{[Microsoft.CodeAnalysis.OutputKind]::WindowsApplication}
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new($kind).WithPlatform([Microsoft.CodeAnalysis.Platform]::X64)
if ($Entry) { $options=$options.WithMainTypeName($Entry) }
$job=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($Name,$trees,$refs,$options)
$exe=Join-Path $PSScriptRoot "out/$OutputName.exe"
$stream=[IO.MemoryStream]::new()
try {
    $result=$job.Emit($stream)
    $result.Diagnostics | ForEach-Object { $_.ToString() }
    if (!$result.Success) { throw "Compilation failed for $Name" }
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot/out")
    [IO.File]::WriteAllBytes($exe,$stream.ToArray())
} finally { $stream.Dispose() }
if ($Export) {
    $arguments=@()
    if ($Reference) { $arguments+=(Resolve-Path -LiteralPath $Reference).Path }
    & $exe @arguments
    if ($LASTEXITCODE) { throw "Cursor export failed for $Name" }
}
