# PowerShell 7 ships Roslyn. Compile in memory, writing only the final PE.
$ErrorActionPreference = 'Stop'
$fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$files = @('mscorlib','System','System.Core','System.Drawing','System.Windows.Forms') | ForEach-Object { "$fx\$_.dll" }
[Microsoft.CodeAnalysis.MetadataReference[]]$refs = foreach($file in $files) { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($file) }
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Preview.cs"))
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::WindowsApplication).WithPlatform([Microsoft.CodeAnalysis.Platform]::X64)
$job = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('TrianglePreview',[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree),$refs,$options)
$stream = [IO.MemoryStream]::new()
$result = $job.Emit($stream)
$result.Diagnostics | ForEach-Object { $_.ToString() }
if (!$result.Success) { throw "Compilation failed" }
[IO.Directory]::CreateDirectory("$PSScriptRoot\out") | Out-Null
[IO.File]::WriteAllBytes("$PSScriptRoot\out\TrianglePreview.exe",$stream.ToArray())
$stream.Dispose()
