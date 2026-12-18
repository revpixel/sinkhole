#requires -Version 7
# Draws src/Sinkhole.App/Assets/Sinkhole.ico: rings sinking into a point, in the Cyberdyne gradient.
Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot '..\src\Sinkhole.App\Assets\Sinkhole.ico'
$images = foreach ($size in 16, 20, 24, 32, 48, 64, 256) {
    $bmp = [Drawing.Bitmap]::new($size, $size)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.ScaleTransform($size / 32, $size / 32)
    $tile = [Drawing.Drawing2D.GraphicsPath]::new()
    foreach ($c in @(1, 1, 180), @(17, 1, 270), @(17, 17, 0), @(1, 17, 90)) { $tile.AddArc($c[0], $c[1], 14, 14, $c[2], 90) }
    $tile.CloseFigure()
    $g.FillPath([Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#070a14')), $tile)
    $brush = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.PointF]::new(4, 6), [Drawing.PointF]::new(28, 27),
        [Drawing.ColorTranslator]::FromHtml('#38bdf8'), [Drawing.ColorTranslator]::FromHtml('#a78bfa'))
    # Small sizes get fewer, thicker rings so they stay readable.
    $rings = if ($size -le 24) { @(5, 6, 22, 10, 2.6), @(10, 14, 12, 6, 2.4) }
             else { @(5, 6, 22, 9, 2), @(8.5, 12, 15, 6.5, 1.8), @(12, 17.5, 8, 4, 1.6) }
    foreach ($r in $rings) { $g.DrawEllipse([Drawing.Pen]::new($brush, $r[4]), $r[0], $r[1], $r[2], $r[3]) }
    $g.FillEllipse($brush, 14.4, 23.4, 3.2, 3.2)
    $ms = [IO.MemoryStream]::new(); $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
    [pscustomobject]@{ Size = $size; Bytes = $ms.ToArray() }
}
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
