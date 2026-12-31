param([switch]$Cross)
$target=if($Cross){@{Name='CrossFusion';Entry='CrossEntry'}}else{@{Name='FusionProbe';Entry='FusionEntry'}}
& "$PSScriptRoot/Compile.ps1" @target -Desktop -Sources Fusion,CrossFusion
