# Rebuild the app's vector mark as a multi-resolution Windows icon.
Add-Type -AssemblyName System.Drawing
$images = foreach ($size in 16,20,24,32,40,48,64,128,256) {
    $bitmap = [Drawing.Bitmap]::new($size, $size)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = 'AntiAlias'
    $g.ScaleTransform($size/64, $size/64)
    $path = [Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc(1,1,30,30,180,90)
    $path.AddArc(33,1,30,30,270,90)
    $path.AddArc(33,33,30,30,0,90)
    $path.AddArc(1,33,30,30,90,90)
    $path.CloseFigure()
    $brush = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(0,0,64,64), [Drawing.Color]::FromArgb(20,188,164), [Drawing.Color]::FromArgb(0,105,112), 55.0)
    $g.FillPath($brush, $path)
    $pen = [Drawing.Pen]::new([Drawing.Color]::White,4.5)
    $pen.StartCap = $pen.EndCap = $pen.LineJoin = 'Round'
    foreach ($turn in 1..4) {
        $g.DrawLine($pen,13,23,13,18)
        $g.DrawArc($pen,13,13,10,10,180,90)
        $g.DrawLine($pen,18,13,23,13)
        $g.TranslateTransform(64,0)
        $g.RotateTransform(90)
    }
    $g.DrawLine($pen,22,42,32,21)
    $g.DrawLine($pen,32,21,42,42)
    $g.DrawLine($pen,26,35,38,35)
    $stream = [IO.MemoryStream]::new()
    $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
    [PSCustomObject]@{Size=$size % 256; Bytes=$stream.ToArray()}
    $bitmap.Dispose()
    $stream.Dispose()
    $g.Dispose()
    $pen.Dispose()
    $brush.Dispose()
    $path.Dispose()
}
$writer = [IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot\Snip.ico"))
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($img in $images) {
    $writer.Write([byte]$img.Size)
    $writer.Write([byte]$img.Size)
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write([uint32]$img.Bytes.Length)
    $writer.Write([uint32]$offset)
    $offset += $img.Bytes.Length
}
foreach ($img in $images) { $writer.Write([byte[]]$img.Bytes) }
$writer.Dispose()
