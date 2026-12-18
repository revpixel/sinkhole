#requires -Version 7
# Runs the tests, then builds dist/Sinkhole.exe: one file that needs no .NET install.
param([switch]$SkipTests)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dist = Join-Path $root 'dist'
if (-not $SkipTests) {
    dotnet test "$root/tests/Sinkhole.Tests" --nologo -v q
    if ($LASTEXITCODE) { throw 'The tests failed, so nothing was published.' }
}
dotnet publish "$root/src/Sinkhole.App" -c Release -r win-x64 --self-contained -o $dist --nologo -v q `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none
if ($LASTEXITCODE) { throw 'The build failed.' }
# The fonts inside the app are under the Open Font License, which has to travel with them.
Copy-Item "$root/src/Sinkhole.App/Assets/Fonts/*.txt" $dist
$hash = (Get-FileHash "$dist/Sinkhole.exe" -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  Sinkhole.exe" | Set-Content "$dist/SHA256SUMS.txt"
"Built $dist\Sinkhole.exe ($([math]::Round((Get-Item "$dist/Sinkhole.exe").Length / 1MB)) MB)"
"SHA-256 $hash"
