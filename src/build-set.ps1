# PowerShell 7 ships Roslyn. Compile in memory, writing only the final PE.
$ErrorActionPreference = 'Stop'
$fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$files = @('mscorlib','System','System.Core','System.Drawing','System.Windows.Forms') | ForEach-Object { "$fx\$_.dll" }
[Microsoft.CodeAnalysis.MetadataReference[]]$refs = foreach($file in $files) { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($file) }
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Preview.cs"))
$set = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\GlassSet.cs"))
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithPlatform([Microsoft.CodeAnalysis.Platform]::X64).WithMainTypeName("GlassSet")
$job = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('GlassSet',[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree,$set),$refs,$options)
$stream = [IO.MemoryStream]::new()
try {
    $result = $job.Emit($stream)
    $result.Diagnostics | ForEach-Object { $_.ToString() }
    if (!$result.Success) { throw "Compilation failed" }
    [IO.Directory]::CreateDirectory("$PSScriptRoot\out") | Out-Null
    [IO.File]::WriteAllBytes("$PSScriptRoot\out\GlassSet.exe",$stream.ToArray())
} finally { $stream.Dispose() }
& "$PSScriptRoot\out\GlassSet.exe"
if ($LASTEXITCODE) {throw 'Cursor export failed'}
