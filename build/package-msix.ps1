#requires -Version 7
<#
Builds the Microsoft Store package, artifacts/msix/Sinkhole_<version>.msixbundle, with x64 and ARM64.
The version comes from Directory.Build.props. It isn't signed: the Store does that.
The identity comes from build/Publisher.local.props (see Publisher.local.props.example). Without it the package is fine for
checking, but can't be uploaded.
#>
param([switch]$SkipTests, [ValidateSet('x64', 'arm64')][string[]]$Architecture = @('x64', 'arm64'))
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'artifacts/msix'
$version = ([xml](Get-Content "$root/Directory.Build.props")).SelectSingleNode('//Version').InnerText + '.0'
if ($version -notmatch '^[1-9]\d*\.\d+\.\d+\.0$') { throw "The Store doesn't take version $version." }

$identity = @{ IdentityName = 'Sinkhole.Placeholder'; Publisher = 'CN=Sinkhole Placeholder'; PublisherDisplayName = 'cyberdynenetwork.com' }
$props = "$PSScriptRoot/Publisher.local.props"
$ready = $true
foreach ($key in @($identity.Keys)) {
    $value = if (Test-Path $props) { ([xml](Get-Content $props)).SelectSingleNode("//SinkholeStore$key")?.InnerText.Trim() }
    if ($value) { $identity[$key] = $value } else { $ready = $false }
}

$sdk = Get-ChildItem "${env:ProgramFiles(x86)}/Windows Kits/10/bin/10.*/x64/makeappx.exe" | Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1
if (-not $sdk) { throw 'Install the Windows SDK for makeappx.exe.' }
function Invoke-Sdk([string]$Tool) {
    $text = & (Join-Path $sdk.Directory "$Tool.exe") @args 2>&1
    if ($LASTEXITCODE) { throw "$Tool failed:`n$($text -join "`n")" }
}

if (-not $SkipTests) {
    dotnet test "$root/tests/Sinkhole.Tests" --nologo -v q
    if ($LASTEXITCODE) { throw 'The tests failed, so nothing was packaged.' }
}
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
$pack = New-Item -ItemType Directory -Force "$out/pack"
# Only the images go in the index, or it would list every file of the app.
$images = New-Item -ItemType Directory -Force "$out/images"
& "$PSScriptRoot/make-icon.ps1" -Package "$images/Assets"

foreach ($arch in $Architecture) {
    $layout = "$out/layout-$arch"
    dotnet publish "$root/src/Sinkhole.App" -c Release -r "win-$arch" --self-contained -o $layout --nologo -v q -p:PublishReadyToRun=true -p:DebugType=none
    if ($LASTEXITCODE) { throw "The $arch build failed." }
    & "$PSScriptRoot/copy-licenses.ps1" -To $layout -Runtime "win-$arch"

    $manifest = Get-Content "$PSScriptRoot/msix/AppxManifest.template.xml" -Raw
    foreach ($key in $identity.Keys) { $manifest = $manifest.Replace("{{$key}}", [Security.SecurityElement]::Escape($identity[$key])) }
    $manifest.Replace('{{Version}}', $version).Replace('{{Architecture}}', $arch) | Set-Content "$layout/AppxManifest.xml"
    Copy-Item "$images/Assets" $layout -Recurse

    Copy-Item "$layout/AppxManifest.xml" $images
    $config = "$out/priconfig.xml"
    Invoke-Sdk makepri createconfig /cf $config /dq en-US /pv 10.0.0 /o
    # One index for all sizes, rather than one for each
    $xml = [xml](Get-Content $config); $split = $xml.SelectSingleNode('//packaging'); [void]$split.ParentNode.RemoveChild($split); $xml.Save($config)
    Invoke-Sdk makepri new /pr "$images" /cf $config /mn "$images/AppxManifest.xml" /of "$layout/resources.pri" /o

    Invoke-Sdk makeappx pack /d $layout /p "$pack/Sinkhole_${version}_$arch.msix" /h SHA256 /o
}
$bundle = "$out/Sinkhole_$version.msixbundle"
Invoke-Sdk makeappx bundle /d "$pack" /p $bundle /bv $version /o
"Built $bundle ($([math]::Round((Get-Item $bundle).Length / 1MB)) MB)"
if (-not $ready) { Write-Warning 'It has a placeholder identity, so the Store will refuse it. Fill in build/Publisher.local.props.' }
