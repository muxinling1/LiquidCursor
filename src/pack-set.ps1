# Inspect the RIFF directory independently of the native first-frame loader.
$root = Join-Path $PSScriptRoot 'out/LiquidDrops'
$items = @('Gallery.png','Details.png','Preview.html','使用说明.txt')
foreach ($size in 32,48,64) {
    $folder = Join-Path $root "$($size)px"
    $static = @(Get-ChildItem -LiteralPath $folder -Filter '*.cur' -File)
    $animations = @(Get-ChildItem -LiteralPath $folder -Filter '*.ani' -File)
    if ($static.Count -ne 15 -or $animations.Count -ne 2) {throw "Unexpected cursor count at $size"}
    foreach ($item in ($static+$animations)) { $items += "$($size)px/$($item.Name)" }
    foreach ($ani in $animations) {
        $bytes = [IO.File]::ReadAllBytes($ani.FullName)
        if ([Text.Encoding]::ASCII.GetString($bytes,8,8) -ne 'ACONanih' -or
            [BitConverter]::ToInt32($bytes,4) -ne $bytes.Length-8 -or
            [BitConverter]::ToInt32($bytes,24) -ne 36 -or [BitConverter]::ToInt32($bytes,28) -ne 36 -or
            [BitConverter]::ToInt32($bytes,48) -ne 2 -or [BitConverter]::ToInt32($bytes,52) -ne 1) {throw "Invalid ANI header"}
        $offset=68
        $frames=[Collections.Generic.HashSet[string]]::new()
        for ($frame=0;$frame -lt 36;$frame++) {
            if ([Text.Encoding]::ASCII.GetString($bytes,$offset,4) -ne 'icon') {throw "Invalid frame"}
            $length=[BitConverter]::ToInt32($bytes,$offset+4)
            $offset+=8
            $point=[BitConverter]::ToUInt32($bytes,$offset+10)
            if ($frame -eq 0) {$hotspot=$point}
            if ($point -ne $hotspot -or $bytes[$offset+6] -ne $size -or $bytes[$offset+7] -ne $size) {throw "Frame placement changed"}
            [void]$frames.Add([Convert]::ToBase64String($bytes,$offset,$length))
            $offset+=$length
        }
        if ($offset -ne $bytes.Length -or $frames.Count -ne 36) {throw "Incomplete animation"}
        Write-Output "$size $($ani.Name) 36 unique frames, 1200 ms, fixed hotspot"
    }
}
$archive=Join-Path $PSScriptRoot 'out/LiquidDrops-02.zip'
if(Test-Path -LiteralPath $archive){$archive=Join-Path $PSScriptRoot ("out/LiquidDrops-02-"+(Get-Date -Format yyyyMMdd-HHmmss-fff)+".zip")}
$zip = [IO.Compression.ZipFile]::Open($archive,[IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($item in $items) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $root $item),"LiquidDrops/$item")
    }
} finally { $zip.Dispose() }
Write-Output $archive
