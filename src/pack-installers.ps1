# PowerShell 7 on Windows. Build and parse packages only. No installation entry point is invoked.
[CmdletBinding()]
param([string]$SourceDirectory = (Join-Path $PSScriptRoot '../cursors'))
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$target = Join-Path $PSScriptRoot 'out/Leaf-Install'
$roles = 'Arrow Help AppStarting Wait Cross IBeam NWPen No SizeNS SizeWE SizeNWSE SizeNESW SizeAll UpArrow Hand Pin Person'.Split()
$files = for ($i=0; $i -lt $roles.Count; $i++) {
    $ext = if ($i -in 2,3) {'ani'} else {'cur'}
    '{0:00}-{1}.{2}' -f ($i+1),$roles[$i],$ext
}
$key = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Control Panel\Cursors\Schemes'
# In-memory bindings to the read-only INF parser. No registry or install methods.
if (-not ('LeafInfReader' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
public sealed class LeafInfReader : IDisposable {
    [StructLayout(LayoutKind.Sequential)]
    struct Context { public IntPtr inf,current; public uint section,line; }
    [DllImport("setupapi.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern IntPtr SetupOpenInfFileW(string file,string cls,uint style,out uint line);
    [DllImport("setupapi.dll")] static extern void SetupCloseInfFile(IntPtr h);
    [DllImport("setupapi.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern int SetupGetLineCountW(IntPtr h,string section);
    [DllImport("setupapi.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern bool SetupGetLineByIndexW(IntPtr h,string section,uint index,out Context ctx);
    [DllImport("setupapi.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern bool SetupGetStringFieldW(ref Context ctx,uint field,StringBuilder text,uint len,out uint size);
    IntPtr handle;
    public LeafInfReader(string file){
        uint line;handle=SetupOpenInfFileW(file,null,2,out line);
        if(handle==new IntPtr(-1))throw new Win32Exception(Marshal.GetLastWin32Error(),"INF parse error at line "+line);
    }
    public int Count(string section){return SetupGetLineCountW(handle,section);}
    public string Field(string section,uint index,uint field){
        Context ctx;var text=new StringBuilder(4096);uint size;
        if(!SetupGetLineByIndexW(handle,section,index,out ctx) ||
           !SetupGetStringFieldW(ref ctx,field,text,4096,out size))throw new Win32Exception(Marshal.GetLastWin32Error());
        return text.ToString();
    }
    public void Dispose(){SetupCloseInfFile(handle);}
}
"@
}
function Write-LeafArchive([string]$Name,[string[]]$Folders) {
    $path=Join-Path $target "$Name.zip"
    $buffer=[IO.MemoryStream]::new()
    try {
        $z=[IO.Compression.ZipArchive]::new($buffer,[IO.Compression.ZipArchiveMode]::Create,$true)
        try {
            foreach($folder in $Folders) {
                foreach($file in @('Install.inf','使用说明.txt')+$files) {
                    $inputFile=Join-Path $target $folder $file
                    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z,$inputFile,"$folder/$file")
                }
            }
        } finally {$z.Dispose()}
        [IO.File]::WriteAllBytes($path,$buffer.ToArray())
    } finally {$buffer.Dispose()}
    $z=[IO.Compression.ZipFile]::OpenRead($path)
    try {
        if($z.Entries.Count -ne 19*$Folders.Count){throw "Incomplete package $Name"}
        foreach($entry in $z.Entries) {
            $stream=$entry.Open()
            try {
                $hash=(Get-FileHash -InputStream $stream).Hash
                if($hash -ne (Get-FileHash -LiteralPath (Join-Path $target $entry.FullName)).Hash){throw $entry.FullName}
            } finally {$stream.Dispose()}
        }
        Write-Output "Verified $Name.zip $($z.Entries.Count) files"
    } finally {$z.Dispose()}
}
$folders=@()
foreach ($n in 32,48,64,96) {
    $scheme="Liquid Leaf - $n px"
    $dest="Cursors\LiquidLeaf\$($n)px"
    $folder="LiquidLeaf-$($n)px"
    $folders+=$folder
    $dir=Join-Path $target $folder
    [void][IO.Directory]::CreateDirectory($dir)
    $values=foreach($file in $files) {
        $original=Join-Path $source "$($n)px" $file
        $local=Join-Path $dir $file
        Copy-Item -LiteralPath $original -Destination $local
        if((Get-FileHash -LiteralPath $original).Hash -ne (Get-FileHash -LiteralPath $local).Hash){throw $file}
        "%10%\$dest\$file"
    }
    $inf=@(
        '; Liquid Leaf - Register a new scheme only. Keep the active scheme intact.'
        '[Version]'
        'Signature="$Windows NT$"'
        'Provider="Liquid Leaf"'
        ''
        '[DefaultInstall]'
        'CopyFiles=Leaf.Files'
        'AddReg=Leaf.Scheme'
        ''
        '[DestinationDirs]'
        "Leaf.Files=10,$dest"
        ''
        '[SourceDisksNames]'
        '1="Liquid Leaf",,,'
        ''
        '[SourceDisksFiles]'
        foreach($file in $files){"$file=1"}
        ''
        '[Leaf.Files]'
        foreach($file in $files){"$file,,,0x00000010"}
        ''
        '[Leaf.Scheme]'
        ('HKLM,"{0}","{1}",0x00020002,"{2}"' -f $key,$scheme,($values -join ','))
        ''
    )
    $path=Join-Path $dir 'Install.inf'
    [IO.File]::WriteAllText($path,($inf -join "`r`n"),[Text.Encoding]::ASCII)
    $reader=[LeafInfReader]::new($path)
    try {
        if($reader.Count('DefaultInstall') -ne 2 -or $reader.Field('DefaultInstall',0,1) -ne 'Leaf.Files' -or
            $reader.Field('DefaultInstall',1,1) -ne 'Leaf.Scheme' -or $reader.Count('Leaf.Files') -ne 17 -or
            $reader.Count('SourceDisksFiles') -ne 17 -or $reader.Count('Leaf.Scheme') -ne 1 -or
            $reader.Field('DestinationDirs',0,1) -ne '10' -or $reader.Field('DestinationDirs',0,2) -ne $dest -or
            $reader.Field('Leaf.Scheme',0,1) -ne 'HKLM' -or $reader.Field('Leaf.Scheme',0,2) -ne $key -or
            $reader.Field('Leaf.Scheme',0,3) -ne $scheme -or $reader.Field('Leaf.Scheme',0,4) -ne '0x00020002'){throw "Invalid INF $n"}
        $paths=$reader.Field('Leaf.Scheme',0,5).Split(',')
        if($paths.Count -ne 17){throw "Invalid slot count $n"}
        for($i=0;$i -lt 17;$i++){
            $expected=Join-Path $env:windir $dest $files[$i]
            if($paths[$i] -ne $expected -or $reader.Field('Leaf.Files',$i,1) -ne $files[$i] -or
               $reader.Field('Leaf.Files',$i,4) -ne '0x00000010' -or $reader.Field('SourceDisksFiles',$i,0) -ne $files[$i]){
                throw "Invalid slot $i $($paths[$i]) expected $expected"
            }
        }
        Write-Output "SetupAPI OK $scheme / 17 paths"
    } finally {$reader.Dispose()}
    $guide=@"
水滴叶片 · $n px
方案名为 $scheme

1. 将压缩包完整解压。Install.inf 和 17 个指针文件须放在同一文件夹。
2. 右键单击 Install.inf，选择“安装”。如果没有看到该选项，先选“显示更多选项”。如出现管理员确认，请核对来源后再决定是否继续。
3. 重新打开鼠标属性（Win + R，输入 main.cpl，回车），在“指针”页的“方案”中选 $scheme，点击“应用”。如果有未保存的自定义组合，请先将原组合另存为一个方案。
4. 随时可以在同一列表中切回原方案。安装其他尺寸时，分别运行对应目录的 Install.inf。

安装后文件位于 %SystemRoot%\$dest，方案供本机用户选择。安装仅新增方案，不自动切换，不覆盖同名文件和方案。重复安装不会更新同名内容。此包仅含原生指针，无后台程序。
"@
    [IO.File]::WriteAllText((Join-Path $dir '使用说明.txt'),$guide,[Text.Encoding]::UTF8)
    Write-LeafArchive $folder @($folder)
}
Write-LeafArchive 'LiquidLeaf-All' $folders
