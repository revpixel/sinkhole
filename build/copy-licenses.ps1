#requires -Version 7
# Puts the licenses of everything inside the app next to it. .NET's own come from the exact runtime that was built in.
param([Parameter(Mandatory)][string]$To, [Parameter(Mandatory)][string]$Runtime)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$folder = New-Item -ItemType Directory -Force (Join-Path $To 'licenses')
Copy-Item "$root/LICENSE", "$root/THIRD-PARTY-NOTICES.md" $To
Copy-Item "$root/src/Sinkhole.App/Assets/Fonts/*.txt" $folder
$config = Get-ChildItem "$root/src/Sinkhole.App/bin/Release/*/$Runtime/Sinkhole.runtimeconfig.json" | Sort-Object LastWriteTime | Select-Object -Last 1
$packages = (dotnet nuget locals global-packages --list) -replace '^global-packages:\s*'
foreach ($part in (Get-Content $config -Raw | ConvertFrom-Json).runtimeOptions.includedFrameworks) {
    $from = Join-Path $packages "$($part.name.ToLowerInvariant()).runtime.$Runtime/$($part.version)"
    $texts = Get-ChildItem $from -File | Where-Object Name -match '^(LICENSE|THIRD-PARTY-NOTICES)'
    if (-not $texts) { throw "No license found in $from" }
    foreach ($text in $texts) { Copy-Item $text "$folder/$($part.name)-$($text.BaseName).txt" }
}
