Add-Type -AssemblyName System.Drawing
$dest = $PSScriptRoot
function New-Logo([int]$size) {
  $b = New-Object System.Drawing.Bitmap $size,$size
  $g = [System.Drawing.Graphics]::FromImage($b)
  $g.SmoothingMode = 'AntiAlias'
  $g.ScaleTransform(($size / 256.0),($size / 256.0))
  $path=New-Object System.Drawing.Drawing2D.GraphicsPath
  $path.AddArc(10,10,66,66,180,90); $path.AddArc(180,10,66,66,270,90); $path.AddArc(180,180,66,66,0,90); $path.AddArc(10,180,66,66,90,90); $path.CloseFigure()
  $brush=New-Object System.Drawing.Drawing2D.LinearGradientBrush ([System.Drawing.Point]::new(0,0)),([System.Drawing.Point]::new(256,256)),([System.Drawing.Color]::FromArgb(29,48,80)),([System.Drawing.Color]::FromArgb(11,20,36))
  $g.FillPath($brush,$path)
  $rim=New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(75,133,180)),2
  $g.DrawPath($rim,$path)
  $arc=New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(50,201,199)),16
  $arc.StartCap='Round'; $arc.EndCap='Round'
  $g.DrawArc($arc,49,46,158,158,157,227)
  $pulse=New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(242,249,255)),13
  $pulse.StartCap='Round'; $pulse.EndCap='Round'; $pulse.LineJoin='Round'
  $pts=[System.Drawing.PointF[]]@([System.Drawing.PointF]::new(49,140),[System.Drawing.PointF]::new(88,140),[System.Drawing.PointF]::new(108,105),[System.Drawing.PointF]::new(132,167),[System.Drawing.PointF]::new(153,125),[System.Drawing.PointF]::new(199,125))
  $g.DrawLines($pulse,$pts)
  $dot=New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(182,149,255))
  $g.FillEllipse($dot,175,182,26,26)
  $g.Dispose(); $path.Dispose(); $brush.Dispose(); $rim.Dispose(); $arc.Dispose(); $pulse.Dispose(); $dot.Dispose()
  return $b
}
$logo=New-Logo 256
$logo.Save((Join-Path $dest 'monitor-icon.png'),[System.Drawing.Imaging.ImageFormat]::Png); $logo.Dispose()
$sizes=@(16,20,24,32,48,64,128,256)
$chunks=@()
foreach($s in $sizes) { $b=New-Logo $s; $m=New-Object IO.MemoryStream; $b.Save($m,[Drawing.Imaging.ImageFormat]::Png); $chunks+=,@($s,$m.ToArray()); $b.Dispose(); $m.Dispose() }
$stream=[IO.File]::Create((Join-Path $dest 'monitor.ico')); $w=New-Object IO.BinaryWriter $stream
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset=6+16*$sizes.Count
foreach($c in $chunks) { $sz=$c[0]; $bytes=[byte[]]$c[1]; $d=if($sz -eq 256){0}else{$sz}; $w.Write([byte]$d); $w.Write([byte]$d); $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$bytes.Length); $w.Write([uint32]$offset); $offset+=$bytes.Length }
foreach($c in $chunks) { $w.Write([byte[]]$c[1]) }
$w.Dispose(); $stream.Dispose()
