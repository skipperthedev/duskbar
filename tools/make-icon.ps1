# Draws cleaner.ico: a viewfinder with one amber wipe through it, on Glide's graphite tile.
param([string]$Out = "$PSScriptRoot\..\src\Duskbar\cleaner.ico")
Add-Type -AssemblyName System.Drawing
$pngs = foreach ($s in 16, 20, 24, 32, 48, 64, 128, 256) {
  $b = New-Object Drawing.Bitmap $s, $s
  $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
  $r = $s * .24; $m = $s * .03; $w = $s - 2 * $m
  $p = New-Object Drawing.Drawing2D.GraphicsPath
  $p.AddArc($m, $m, 2*$r, 2*$r, 180, 90); $p.AddArc($m+$w-2*$r, $m, 2*$r, 2*$r, 270, 90)
  $p.AddArc($m+$w-2*$r, $m+$w-2*$r, 2*$r, 2*$r, 0, 90); $p.AddArc($m, $m+$w-2*$r, 2*$r, 2*$r, 90, 90); $p.CloseFigure()
  $fill = New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.PointF 0,0), (New-Object Drawing.PointF 0,$s), ([Drawing.Color]::FromArgb(74,76,86)), ([Drawing.Color]::FromArgb(36,37,42))
  $g.FillPath($fill, $p)
  function Stroke($thick, $color, [double[]]$at) {
    $pen = New-Object Drawing.Pen $color, ([single]($s * $thick)); $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
    $points = for ($i = 0; $i -lt $at.Count; $i += 2) { New-Object Drawing.PointF ([single]($s * $at[$i])), ([single]($s * $at[$i+1])) }
    $g.DrawLines($pen, [Drawing.PointF[]]$points)
  }
  $tick = [Drawing.Color]::FromArgb(235, 240, 239, 235); $t = $(if ($s -ge 32) { .055 } else { .09 })
  Stroke $t $tick .24,.4,.24,.24,.4,.24; Stroke $t $tick .6,.24,.76,.24,.76,.4; Stroke $t $tick .24,.6,.24,.76,.4,.76; Stroke $t $tick .6,.76,.76,.76,.76,.6
  Stroke $(if ($s -ge 32) { .1 } else { .14 }) ([Drawing.Color]::FromArgb(255, 200, 61)) .4,.6,.6,.4
  $ms = New-Object IO.MemoryStream; $b.Save($ms, 'Png'); ,@{ Size = $s; Data = $ms.ToArray() }
}
$o = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $o
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$pngs.Count)
$at = 6 + 16 * $pngs.Count
foreach ($i in $pngs) {
  $d = if ($i.Size -eq 256) { 0 } else { $i.Size }
  $bw.Write([byte]$d); $bw.Write([byte]$d); $bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]32)
  $bw.Write([uint32]$i.Data.Length); $bw.Write([uint32]$at); $at += $i.Data.Length
}
foreach ($i in $pngs) { $bw.Write([byte[]]$i.Data) }
[IO.File]::WriteAllBytes($Out, $o.ToArray())
