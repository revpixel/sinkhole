#requires -Version 7
# Draws src/Sinkhole.App/Assets/Sinkhole.ico: rings sinking into a point, in the Cyberdyne gradient.
# -Package <folder>: draws the images of the Store package there instead, and -Store <folder> the logos of its Store page.
param([string]$Package, [string]$Store)
Add-Type -AssemblyName System.Drawing

# The icon, on its tile. With -Width and -Height: in the middle of a filled picture of that size.
function Get-Icon([int]$Size, [int]$Width, [int]$Height) {
    $filled = $Width -gt 0
    if (-not $filled) { $Width = $Height = $Size }
    $bmp = [Drawing.Bitmap]::new($Width, $Height)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    if ($filled) { $g.Clear([Drawing.ColorTranslator]::FromHtml('#070a14')) }
    $g.TranslateTransform(($Width - $Size) / 2, ($Height - $Size) / 2)
    $g.ScaleTransform($Size / 32, $Size / 32)
    $tile = [Drawing.Drawing2D.GraphicsPath]::new()
    foreach ($c in @(1, 1, 180), @(17, 1, 270), @(17, 17, 0), @(1, 17, 90)) { $tile.AddArc($c[0], $c[1], 14, 14, $c[2], 90) }
    $tile.CloseFigure()
    $g.FillPath([Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#070a14')), $tile)
    $brush = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.PointF]::new(4, 6), [Drawing.PointF]::new(28, 27),
        [Drawing.ColorTranslator]::FromHtml('#38bdf8'), [Drawing.ColorTranslator]::FromHtml('#a78bfa'))
    # Small sizes get fewer, thicker rings so they stay readable.
    $rings = if ($Size -le 24) { @(5, 6, 22, 10, 2.6), @(10, 14, 12, 6, 2.4) }
             else { @(5, 6, 22, 9, 2), @(8.5, 12, 15, 6.5, 1.8), @(12, 17.5, 8, 4, 1.6) }
    foreach ($r in $rings) { $g.DrawEllipse([Drawing.Pen]::new($brush, $r[4]), $r[0], $r[1], $r[2], $r[3]) }
    $g.FillEllipse($brush, 14.4, 23.4, 3.2, 3.2)
    $ms = [IO.MemoryStream]::new(); $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
    return , $ms.ToArray()
}

if ($Package -or $Store) {
    $folder = (New-Item -ItemType Directory -Force ($Package ? $Package : $Store)).FullName
    function Save([string]$Name, [byte[]]$Bytes) { [IO.File]::WriteAllBytes("$folder/$Name.png", $Bytes) }
    if ($Store) {
        foreach ($size in 300, 1080) { Save "logo-$size" (Get-Icon ($size * 0.8) $size $size) }
        Save 'poster-720x1080' (Get-Icon 560 720 1080)
        return
    }
    foreach ($scale in 100, 150, 200, 400) {
        $x = $scale / 100
        Save "Square44x44Logo.scale-$scale" (Get-Icon (44 * $x))
        Save "StoreLogo.scale-$scale" (Get-Icon (50 * $x))
        Save "Square150x150Logo.scale-$scale" (Get-Icon (96 * $x) (150 * $x) (150 * $x))
        Save "Wide310x150Logo.scale-$scale" (Get-Icon (96 * $x) (310 * $x) (150 * $x))
    }
    # For the taskbar and the Start menu. Without the unplated ones Windows puts them on a square of its own.
    foreach ($size in 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256) {
        foreach ($form in '', '_altform-unplated', '_altform-lightunplated') { Save "Square44x44Logo.targetsize-$size$form" (Get-Icon $size) }
    }
    return
}

$out = Join-Path $PSScriptRoot '..\src\Sinkhole.App\Assets\Sinkhole.ico'
$images = foreach ($size in 16, 20, 24, 32, 48, 64, 256) { [pscustomobject]@{ Size = $size; Bytes = Get-Icon $size } }
$w = [IO.BinaryWriter]::new([IO.File]::Create($out))
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($i in $images) {
    $edge = [byte]($i.Size % 256)
    $w.Write($edge); $w.Write($edge); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$i.Bytes.Length); $w.Write([uint32]$offset); $offset += $i.Bytes.Length
}
foreach ($i in $images) { $w.Write([byte[]]$i.Bytes) }
$w.Dispose()
"Wrote $out"
