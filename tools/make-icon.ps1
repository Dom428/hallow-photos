# Draws src\hallow.ico (the app icon): an orange photo - a sun over two hills - with a small "backed up" check, on the Hallow dark tile.
# Run once; the .ico is committed. -Png <file> -Size <n> also writes one big PNG (Hallow Photos for Android makes its launcher icon from it).
param([string]$Png, [int]$Size = 1024, [switch]$NoTile)
Add-Type -AssemblyName System.Drawing
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
function RoundRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $p.AddArc($x, $y, 2 * $r, 2 * $r, 180, 90); $p.AddArc($x + $w - 2 * $r, $y, 2 * $r, 2 * $r, 270, 90)
    $p.AddArc($x + $w - 2 * $r, $y + $h - 2 * $r, 2 * $r, 2 * $r, 0, 90); $p.AddArc($x, $y + $h - 2 * $r, 2 * $r, 2 * $r, 90, 90); $p.CloseFigure(); $p
}
function Draw([int]$s, [bool]$tile) {
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.Clear([Drawing.Color]::Transparent)
    $w = [single]($s - 1); $dark = [Drawing.Color]::FromArgb(0x21, 0x1B, 0x2A)
    if ($tile) { $g.FillPath((New-Object Drawing.SolidBrush $dark), (RoundRect 0 0 $w $w ([single]($s * 0.22)))) }
    $orange = [Drawing.Color]::FromArgb(0xF0, 0x78, 0x20); $deep = [Drawing.Color]::FromArgb(0xB8, 0x52, 0x10); $light = [Drawing.Color]::FromArgb(0xFF, 0xC0, 0x7A)
    # the photo: an orange card with a dark window
    $x0 = [single]($s * 0.15); $y0 = [single]($s * 0.20); $pw = [single]($s * 0.70); $ph = [single]($s * 0.58)
    $g.FillPath((New-Object Drawing.SolidBrush $orange), (RoundRect $x0 $y0 $pw $ph ([single][Math]::Max(1, $s * 0.08))))
    $in = [single][Math]::Max(1, $s * 0.06)
    $win = RoundRect ($x0 + $in) ($y0 + $in) ($pw - 2 * $in) ($ph - 2 * $in) ([single][Math]::Max(1, $s * 0.04))
    $g.FillPath((New-Object Drawing.SolidBrush $dark), $win)
    $g.SetClip($win)
    # the sun and two hills
    $r = [single]($s * 0.075); $g.FillEllipse((New-Object Drawing.SolidBrush $light), [single]($s * 0.60), [single]($s * 0.30), 2 * $r, 2 * $r)
    $hill1 = New-Object Drawing.Drawing2D.GraphicsPath
    $hill1.AddPolygon([Drawing.PointF[]]@((New-Object Drawing.PointF ([single]($s * 0.14)), ([single]($s * 0.80))), (New-Object Drawing.PointF ([single]($s * 0.40)), ([single]($s * 0.44))), (New-Object Drawing.PointF ([single]($s * 0.66)), ([single]($s * 0.80)))))
    $g.FillPath((New-Object Drawing.SolidBrush $orange), $hill1)
    $hill2 = New-Object Drawing.Drawing2D.GraphicsPath
    $hill2.AddPolygon([Drawing.PointF[]]@((New-Object Drawing.PointF ([single]($s * 0.44)), ([single]($s * 0.80))), (New-Object Drawing.PointF ([single]($s * 0.64)), ([single]($s * 0.54))), (New-Object Drawing.PointF ([single]($s * 0.88)), ([single]($s * 0.80)))))
    $g.FillPath((New-Object Drawing.SolidBrush $deep), $hill2)
    $g.ResetClip()
    # the "kept safe" badge: a round check at the bottom right
    if ($s -ge 24) {
        $cr = [single]($s * 0.17); $cx = [single]($s * 0.79); $cy = [single]($s * 0.77)
        $g.FillEllipse((New-Object Drawing.SolidBrush $dark), $cx - $cr - $s * 0.03, $cy - $cr - $s * 0.03, 2 * ($cr + $s * 0.03), 2 * ($cr + $s * 0.03))
        $g.FillEllipse((New-Object Drawing.SolidBrush $light), $cx - $cr, $cy - $cr, 2 * $cr, 2 * $cr)
        $pen = New-Object Drawing.Pen $dark, ([single][Math]::Max(1.4, $s * 0.045)); $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
        $g.DrawLines($pen, [Drawing.PointF[]]@((New-Object Drawing.PointF ($cx - $cr * 0.45), $cy), (New-Object Drawing.PointF ($cx - $cr * 0.1), ($cy + $cr * 0.38)), (New-Object Drawing.PointF ($cx + $cr * 0.5), ($cy - $cr * 0.35))))
    }
    $g.Dispose(); $b
}
if ($Png) { $bm = Draw $Size (-not $NoTile); $bm.Save($Png, [Drawing.Imaging.ImageFormat]::Png); $bm.Dispose(); "Wrote $Png"; return }
$pngs = foreach ($s in $sizes) { $bm = Draw $s $true; $ms = New-Object IO.MemoryStream; $bm.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $bm.Dispose(); , $ms.ToArray() }
$out = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $out
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $bw.Write([byte]($s % 256)); $bw.Write([byte]($s % 256)); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$off); $off += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot '..\src\hallow.ico'), $out.ToArray())
"Wrote src\hallow.ico"
