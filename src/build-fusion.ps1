# PowerShell 7 ships Roslyn. Compile in memory, writing only the final PE.
param([switch]$Cross)
$ErrorActionPreference = 'Stop'
$fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$md = "$env:windir\System32\WinMetadata"
$files = @('mscorlib','System','System.Core','System.Drawing','System.Windows.Forms','System.Runtime','System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime','System.Numerics','System.Numerics.Vectors') | ForEach-Object { "$fx\$_.dll" }
$files += @('Windows.Foundation','Windows.UI','Windows.Graphics','Windows.System','Windows.ApplicationModel') | ForEach-Object { "$md\$_.winmd" }
[Microsoft.CodeAnalysis.MetadataReference[]]$refs = foreach($file in $files) { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($file) }
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\GlassProbe.cs"))
$effects = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Effects.cs"))
$relay = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Round3.cs"))
$four = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Round4.cs"))
$five = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Round5.cs"))
$six = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Round6.cs"))
$seven = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Round7.cs"))
$eight = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Round8.cs"))
$nine = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Round9.cs"))
$ten = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Round10.cs"))
$eleven = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Round11.cs"))
$twelve = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Round12.cs"))
$fourteen = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Round14.cs"))
$fifteen = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Round15.cs"))
$sixteen = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Round16.cs"))
$desktop = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\DesktopLens.cs"))
$preview = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Preview.cs"))
$speed = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\LensPerformance.cs"))
$fusion = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Fusion.cs"))
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::WindowsApplication).WithPlatform([Microsoft.CodeAnalysis.Platform]::X64).WithMainTypeName("FusionEntry")
$pair = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\CrossFusion.cs"))
$name = 'FusionProbe'
if ($Cross) { $name = 'CrossFusion'; $options = $options.WithMainTypeName('CrossEntry') }
$job = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($name,[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree,$effects,$relay,$four,$five,$six,$seven,$eight,$nine,$ten,$eleven,$twelve,$fourteen,$fifteen,$sixteen,$desktop,$preview,$speed,$fusion,$pair),$refs,$options)
$stream = [IO.MemoryStream]::new()
$result = $job.Emit($stream)
$result.Diagnostics | ForEach-Object { $_.ToString() }
if (!$result.Success) { throw "Compilation failed" }
[IO.Directory]::CreateDirectory("$PSScriptRoot\out") | Out-Null
[IO.File]::WriteAllBytes("$PSScriptRoot\out\$name.exe",$stream.ToArray())
$stream.Dispose()
