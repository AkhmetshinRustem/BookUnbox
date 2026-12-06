Add-Type -AssemblyName System.Drawing
$frames = foreach ($size in 16,20,24,32,40,48,64,128,256) {
    $bitmap = [Drawing.Bitmap]::new($size, $size)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = 'AntiAlias'
    $g.ScaleTransform($size / 64.0, $size / 64.0)
    $tile = [Drawing.Drawing2D.GraphicsPath]::new()
    $tile.AddArc(1,1,24,24,180,90)
    $tile.AddArc(39,1,24,24,270,90)
    $tile.AddArc(39,39,24,24,0,90)
    $tile.AddArc(1,39,24,24,90,90)
    $tile.CloseFigure()
    $gradient = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(0,0,64,64), [Drawing.ColorTranslator]::FromHtml('#294465'), [Drawing.ColorTranslator]::FromHtml('#111B32'), 65)
    $g.FillPath($gradient, $tile)
    $paper = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#F4F5FF'))
    $mint = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#5EEAD4'))
    $g.FillPolygon($paper, [Drawing.Point[]]@([Drawing.Point]::new(11,16),[Drawing.Point]::new(23,16),[Drawing.Point]::new(30,20),[Drawing.Point]::new(30,47),[Drawing.Point]::new(23,43),[Drawing.Point]::new(11,43)))
    $g.FillPolygon($paper, [Drawing.Point[]]@([Drawing.Point]::new(34,20),[Drawing.Point]::new(41,16),[Drawing.Point]::new(53,16),[Drawing.Point]::new(53,43),[Drawing.Point]::new(41,43),[Drawing.Point]::new(34,47)))
    $g.FillPolygon($mint, [Drawing.Point[]]@([Drawing.Point]::new(42,13),[Drawing.Point]::new(49,13),[Drawing.Point]::new(49,31),[Drawing.Point]::new(45,28),[Drawing.Point]::new(42,31)))
    $stream = [IO.MemoryStream]::new()
    $bitmap.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
    [pscustomobject]@{ Size = $size; Data = $stream.ToArray() }
    $stream.Dispose()
    $mint.Dispose()
    $paper.Dispose()
    $gradient.Dispose()
    $tile.Dispose()
    $g.Dispose()
    $bitmap.Dispose()
}
$writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'BookUnbox.ico')))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$frames.Count)
    $offset = 6 + 16 * $frames.Count
    foreach ($frame in $frames) {
        $dimension = [byte]($frame.Size % 256)
        $writer.Write($dimension)
        $writer.Write($dimension)
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$frame.Data.Length)
        $writer.Write([uint32]$offset)
        $offset += $frame.Data.Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame.Data) }
} finally { $writer.Dispose() }
