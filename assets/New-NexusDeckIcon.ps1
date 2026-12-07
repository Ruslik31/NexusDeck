param([string]$OutputPath=(Join-Path $PSScriptRoot 'NexusDeck.ico'))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$frames = [Collections.Generic.List[object]]::new()
foreach($size in 16,20,24,32,40,48,64,96,128,256){
 $image=[Drawing.Bitmap]::new($size,$size,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
 try{
  $g=[Drawing.Graphics]::FromImage($image)
  try {
   $g.Clear([Drawing.Color]::Transparent)
   $g.SmoothingMode=[Drawing.Drawing2D.SmoothingMode]::AntiAlias
   $g.ScaleTransform($size/256.0,$size/256.0)
   $tile=[Drawing.Drawing2D.GraphicsPath]::new()
   $ink=[Drawing.Pen]::new([Drawing.Color]::FromArgb(24,22,25),25)
   try{
    $tile.AddArc(12,12,100,100,180,90); $tile.AddArc(144,12,100,100,270,90)
    $tile.AddArc(144,144,100,100,0,90); $tile.AddArc(12,144,100,100,90,90);$tile.CloseFigure()
    $fill=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(0,0,256,256),[Drawing.Color]::FromArgb(255,195,132),[Drawing.Color]::FromArgb(244,144,73),45.0)
    try{$g.FillPath($fill,$tile)}finally{$fill.Dispose()}
    $ink.StartCap=[Drawing.Drawing2D.LineCap]::Round;$ink.EndCap=[Drawing.Drawing2D.LineCap]::Round
    $ink.LineJoin=[Drawing.Drawing2D.LineJoin]::Round
    $g.DrawLines($ink,[Drawing.PointF[]]@([Drawing.PointF]::new(78,180),[Drawing.PointF]::new(78,76),[Drawing.PointF]::new(178,180),[Drawing.PointF]::new(178,76)))
   }finally{$ink.Dispose();$tile.Dispose()}
  }finally{$g.Dispose()}
  $png=[IO.MemoryStream]::new()
  try{$image.Save($png,[Drawing.Imaging.ImageFormat]::Png);$frames.Add(@{Size=$size;Bytes=$png.ToArray()})}finally{$png.Dispose()}
 }finally{$image.Dispose()}
}
$out=[IO.BinaryWriter]::new([IO.File]::Open($OutputPath,[IO.FileMode]::Create))
try {
 $out.Write([uint16]0);$out.Write([uint16]1);$out.Write([uint16]$frames.Count)
 $offset=6+16*$frames.Count
 foreach($frame in $frames){
  $n=[byte]($frame.Size % 256);$out.Write($n);$out.Write($n)
  $out.Write([byte]0);$out.Write([byte]0);$out.Write([uint16]1);$out.Write([uint16]32)
  $out.Write([uint32]$frame.Bytes.Length);$out.Write([uint32]$offset);$offset+=$frame.Bytes.Length
 }
 foreach($frame in $frames){$out.Write([byte[]]$frame.Bytes)}
}finally{$out.Dispose()}
