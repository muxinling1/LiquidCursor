# Standalone observer. Do not link the renderer or the cursor replacement code.
$ErrorActionPreference = 'Stop'
$fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
[Microsoft.CodeAnalysis.MetadataReference[]]$refs = foreach ($name in 'mscorlib','System','System.Core','System.Drawing','System.Windows.Forms') {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$fx\$name.dll")
}
foreach ($name in 'UIAutomationClient','UIAutomationTypes','WindowsBase') {
    $refs += [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$fx\WPF\$name.dll")
}
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Observer.cs"))
$signals = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\MenuSignals.cs"))
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::WindowsApplication).WithPlatform([Microsoft.CodeAnalysis.Platform]::X64)
$job = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('CursorObserver',[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree,$signals),$refs,$options)
$stream = [IO.MemoryStream]::new()
try {
    $result = $job.Emit($stream)
    $result.Diagnostics | ForEach-Object { $_.ToString() }
    if (!$result.Success) { throw "Compilation failed" }
    [IO.Directory]::CreateDirectory("$PSScriptRoot\out") | Out-Null
    [IO.File]::WriteAllBytes("$PSScriptRoot\out\CursorObserver.exe",$stream.ToArray())
} finally { $stream.Dispose() }
