param([Parameter(Mandatory)][string]$Reference)
& "$PSScriptRoot/Compile.ps1" -Name LeafProof -Entry LeafEntry -Export -Sources Leaf -Reference $Reference
