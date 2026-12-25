# Draws the app icon from vectors and packs it as Stifinder.ico (16 to 256 px).
# Run it again after changing the drawing:  powershell -File lav-ikon.ps1 [-Preview <folder>]
param([string]$Preview)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase

# The trail is an S on its way to a mark. Small sizes get a thicker line and no contours.
function Get-Drawing([int]$size) {
    $line = if ($size -le 20) { 34 } elseif ($size -le 32) { 28 } elseif ($size -le 48) { 24 } else { 20 }
    $dot = if ($size -le 20) { 36 } elseif ($size -le 32) { 32 } else { 27 }
    $contours = if ($size -lt 48) { '' } else { @'
      <GeometryDrawing Geometry="M256,150 C222,170 214,128 176,132 C132,137 128,28 170,0"><GeometryDrawing.Pen><Pen Brush="#1FFFFFFF" Thickness="3"/></GeometryDrawing.Pen></GeometryDrawing>
      <GeometryDrawing Geometry="M256,186 C206,208 196,166 160,170 C92,176 88,40 118,0"><GeometryDrawing.Pen><Pen Brush="#16FFFFFF" Thickness="3"/></GeometryDrawing.Pen></GeometryDrawing>
      <GeometryDrawing Geometry="M256,224 C190,250 176,212 138,214 C44,220 40,60 62,0"><GeometryDrawing.Pen><Pen Brush="#0FFFFFFF" Thickness="3"/></GeometryDrawing.Pen></GeometryDrawing>
'@ }
    $xaml = @"
<DrawingGroup xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
  <DrawingGroup.ClipGeometry><RectangleGeometry Rect="0,0,256,256" RadiusX="60" RadiusY="60"/></DrawingGroup.ClipGeometry>
  <GeometryDrawing>
    <GeometryDrawing.Geometry><RectangleGeometry Rect="0,0,256,256"/></GeometryDrawing.Geometry>
    <GeometryDrawing.Brush>
      <LinearGradientBrush StartPoint="0.2,0" EndPoint="0.8,1">
        <GradientStop Color="#FF3C424E" Offset="0"/><GradientStop Color="#FF1C1F27" Offset="0.62"/><GradientStop Color="#FF13151B" Offset="1"/>
      </LinearGradientBrush>
    </GeometryDrawing.Brush>
  </GeometryDrawing>
  $contours
  <GeometryDrawing Geometry="M62,198 C112,198 156,186 156,152 C156,116 94,124 94,90 C94,68 120,62 150,62">
    <GeometryDrawing.Pen>
      <Pen Thickness="$line" StartLineCap="Round" EndLineCap="Round">
        <Pen.Brush><LinearGradientBrush StartPoint="0,1" EndPoint="0.6,0"><GradientStop Color="#FF8F96A3" Offset="0"/><GradientStop Color="#FFF3F5F8" Offset="0.75"/></LinearGradientBrush></Pen.Brush>
      </Pen>
    </GeometryDrawing.Pen>
  </GeometryDrawing>
  <GeometryDrawing Brush="#FFFFB070">
    <GeometryDrawing.Geometry><EllipseGeometry Center="190,62" RadiusX="$dot" RadiusY="$dot"/></GeometryDrawing.Geometry>
  </GeometryDrawing>
  <GeometryDrawing>
    <GeometryDrawing.Geometry><RectangleGeometry Rect="2,2,252,252" RadiusX="58" RadiusY="58"/></GeometryDrawing.Geometry>
    <GeometryDrawing.Pen><Pen Thickness="4"><Pen.Brush><LinearGradientBrush StartPoint="0,0" EndPoint="0,1"><GradientStop Color="#55FFFFFF" Offset="0"/><GradientStop Color="#0AFFFFFF" Offset="0.5"/></LinearGradientBrush></Pen.Brush></Pen></GeometryDrawing.Pen>
  </GeometryDrawing>
</DrawingGroup>
"@
    [System.Windows.Markup.XamlReader]::Parse($xaml)
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = foreach ($size in $sizes) {
    $visual = New-Object System.Windows.Media.DrawingVisual
    $context = $visual.RenderOpen()
    $context.PushTransform((New-Object System.Windows.Media.ScaleTransform ($size / 256), ($size / 256)))
    $context.DrawDrawing((Get-Drawing $size))
    $context.Close()
    $bitmap = New-Object System.Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([System.Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = New-Object System.IO.MemoryStream
    $encoder.Save($stream)
    if ($Preview) { [System.IO.File]::WriteAllBytes((Join-Path $Preview "ikon-$size.png"), $stream.ToArray()) }
    , $stream.ToArray()
}

$file = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter $file
$writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $edge = [byte]($sizes[$i] % 256) # 0 means 256
    $writer.Write($edge); $writer.Write($edge); $writer.Write([byte]0); $writer.Write([byte]0)
    $writer.Write([uint16]1); $writer.Write([uint16]32); $writer.Write([uint32]$images[$i].Length); $writer.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($image in $images) { $writer.Write([byte[]]$image) }
[System.IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'Stifinder.ico'), $file.ToArray())
