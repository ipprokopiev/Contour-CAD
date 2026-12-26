# Regenerate the Windows icon from original geometry. Run from PowerShell on Windows.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
function New-ContourFrame([int]$size) {
    $drawing = [Windows.Media.DrawingVisual]::new()
    $ctx = $drawing.RenderOpen()
    $ctx.PushTransform([Windows.Media.ScaleTransform]::new($size/256,$size/256))
    function New-FaceBrush([string]$a,[string]$b,[int]$angle=90) {
        [Windows.Media.LinearGradientBrush]::new([Windows.Media.ColorConverter]::ConvertFromString($a),[Windows.Media.ColorConverter]::ConvertFromString($b),[double]$angle)
    }
    function Write-Face([string]$path,$brush) {
        $ctx.DrawGeometry($brush,$null,[Windows.Media.Geometry]::Parse($path))
    }
    $tile = 'M128 5 C183 5 211 5 231 25 C251 45 251 73 251 128 C251 183 251 211 231 231 C211 251 183 251 128 251 C73 251 45 251 25 231 C5 211 5 183 5 128 C5 73 5 45 25 25 C45 5 73 5 128 5Z'
    Write-Face $tile (New-FaceBrush '#66DFFF' '#092685')
    $ctx.PushTransform([Windows.Media.TranslateTransform]::new(0,2))
    $ctx.PushClip([Windows.Media.Geometry]::Parse($tile))
    Write-Face $tile (New-FaceBrush '#13BEFF' '#1830BB' 63)
    Write-Face 'M45 178 L163 296 256 260 271 131 212 76 112 69 Z' (New-FaceBrush '#20104DBE' '#91022078' 57)
    $ctx.Pop()
    $ctx.Pop()
    # Open hexagonal milled section, with a recessed inner wall and two machined ends.
    Write-Face 'M44 80 L128 32 212 80 174 102 128 76 82 102 82 154 128 180 174 154 212 176 128 224 44 176Z' (New-FaceBrush '#F9FFFF' '#ACE2FF')
    Write-Face 'M44 80 L128 32 212 80 174 102 128 76 82 102 Z' (New-FaceBrush '#FFFFFF' '#E9FCFF')
    Write-Face 'M44 80 L82 102 82 154 44 176Z' (New-FaceBrush '#84E7FF' '#52B4FF' 66)
    Write-Face 'M44 176 L82 154 128 180 174 154 212 176 128 224Z' (New-FaceBrush '#FAFFFF' '#AFDAFF' 115)
    Write-Face 'M128 180 L174 154 212 176 128 224Z' (New-FaceBrush '#77DCFF' '#32B5FC' 48)
    if ($size -ge 24) {
        Write-Face 'M82 102 L128 76 128 101 104 115 104 141 82 154Z' (New-FaceBrush '#407DDC' '#1449B6' 103)
        Write-Face 'M128 76 L174 102 174 127 128 101Z' (New-FaceBrush '#9CEDFF' '#3697F7' 105)
        Write-Face 'M174 102 L212 80 212 105 174 127Z' (New-FaceBrush '#66D6F9' '#20A4F4')
        Write-Face 'M44 80 L82 101 128 75 174 101 212 80 174 103 128 77 82 103Z' ([Windows.Media.Brushes]::White)
    }
    $ctx.Pop()
    $ctx.Close()
    $bmp = [Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($drawing)
    $png = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $stream = [IO.MemoryStream]::new()
    $png.Save($stream)
    return ,$stream.ToArray()
}
[IO.File]::WriteAllBytes("$PSScriptRoot/Contour.png",(New-ContourFrame 512))
$sizes = 16,20,24,32,40,48,64,96,128,256
$stream = [IO.MemoryStream]::new()
$ico = [IO.BinaryWriter]::new($stream)
$ico.Write([uint16]0)
$ico.Write([uint16]1)
$ico.Write([uint16]$sizes.Count)
$frames = @{}
$offset = 6+16*$sizes.Count
foreach ($s in $sizes) {
    $frames[$s] = New-ContourFrame $s
    $ico.Write([uint32](($s%256)*257))
    $ico.Write([uint16]1)
    $ico.Write([uint16]32)
    $ico.Write([int]$frames[$s].Length)
    $ico.Write([int]$offset)
    $offset += $frames[$s].Length
}
foreach ($s in $sizes) { $ico.Write([byte[]]$frames[$s]) }
$ico.Flush()
[IO.File]::WriteAllBytes("$PSScriptRoot/Contour.ico",$stream.ToArray())
$ico.Dispose()
