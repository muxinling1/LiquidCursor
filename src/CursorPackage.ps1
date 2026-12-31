$ErrorActionPreference='Stop'
if (-not ('CursorCatalog' -as [type])) {
    Add-Type -TypeDefinition ([IO.File]::ReadAllText("$PSScriptRoot/CursorCatalog.cs"))
}

function Export-CursorPackage {
    param([string]$FolderName,[string]$ArchiveName,[int[]]$Sizes,[string[]]$Extras)
    $root=Join-Path $PSScriptRoot "out/$FolderName"
    $items=@('Gallery.png')+@($Extras)+@('Preview.html','使用说明.txt')
    $frames=[CursorCatalog]::Frames
    $ticks=[CursorCatalog]::FrameTicks
    $duration=$frames*$ticks*1000/60
    $expected=[CursorCatalog]::Files()
    foreach ($size in $Sizes) {
        $folder=Join-Path $root "$($size)px"
        $static=@(Get-ChildItem -LiteralPath $folder -Filter '*.cur' -File)
        $animations=@(Get-ChildItem -LiteralPath $folder -Filter '*.ani' -File)
        $actual=@(($static+$animations) | ForEach-Object Name)
        if(Compare-Object $expected $actual){throw "Unexpected cursor files at $size"}
        foreach ($file in $actual) { $items+="$($size)px/$file" }
        # Independently inspect every RIFF frame, including the hotspot.
        foreach ($ani in $animations) {
            $bytes = [IO.File]::ReadAllBytes($ani.FullName)
            if ([Text.Encoding]::ASCII.GetString($bytes,8,8) -ne 'ACONanih' -or
                [BitConverter]::ToInt32($bytes,4) -ne $bytes.Length-8 -or
                [BitConverter]::ToInt32($bytes,24) -ne $frames -or [BitConverter]::ToInt32($bytes,28) -ne $frames -or
                [BitConverter]::ToInt32($bytes,48) -ne $ticks -or [BitConverter]::ToInt32($bytes,52) -ne 1) {throw "Invalid ANI header"}
            $offset=68
            $unique=[Collections.Generic.HashSet[string]]::new()
            for ($frame=0;$frame -lt $frames;$frame++) {
                if ([Text.Encoding]::ASCII.GetString($bytes,$offset,4) -ne 'icon') {throw "Invalid frame"}
                $length=[BitConverter]::ToInt32($bytes,$offset+4)
                $offset+=8
                $point=[BitConverter]::ToUInt32($bytes,$offset+10)
                if ($frame -eq 0) {$hotspot=$point}
                if ($point -ne $hotspot -or $bytes[$offset+6] -ne $size -or $bytes[$offset+7] -ne $size) {throw "Frame placement changed"}
                [void]$unique.Add([Convert]::ToBase64String($bytes,$offset,$length))
                $offset+=$length
            }
            if ($offset -ne $bytes.Length -or $unique.Count -ne $frames) {throw "Incomplete animation"}
            Write-Output "$size $($ani.Name) $frames unique frames, $duration ms, fixed hotspot"
        }
    }
    $archive=Join-Path $PSScriptRoot "out/$ArchiveName.zip"
    if(Test-Path -LiteralPath $archive){
        $archive=Join-Path $PSScriptRoot ("out/$ArchiveName-"+(Get-Date -Format yyyyMMdd-HHmmss-fff)+".zip")
    }
    $zip=[IO.Compression.ZipFile]::Open($archive,[IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($item in $items) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $root $item),"$FolderName/$item")
        }
    } finally { $zip.Dispose() }
    Write-Output $archive
}
