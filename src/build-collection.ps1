param([Parameter(Mandatory)][string]$Reference)
& "$PSScriptRoot/Compile.ps1" -Name LeafSuite -Entry CollectionEntry -Export -Sources Leaf,LeafCollection -Reference $Reference
