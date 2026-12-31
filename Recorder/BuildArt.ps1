# Generate all application icon sizes from the same transparent source.
param([Parameter(Mandatory=$true)][string] $OutputFolder)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$source=Join-Path $PSScriptRoot 'Art\Camera.png'
$icon=Join-Path $OutputFolder 'Camera.ico'
$picture=Join-Path $OutputFolder 'Portrait.png'
$inputFile=Get-Item -LiteralPath $source
if((Test-Path -LiteralPath $icon) -and (Test-Path -LiteralPath $picture) -and
   (Get-Item $icon).LastWriteTimeUtc -gt $inputFile.LastWriteTimeUtc -and
   (Get-Item $icon).LastWriteTimeUtc -gt (Get-Item $PSCommandPath).LastWriteTimeUtc) {return}
$bitmap=[Drawing.Bitmap]::new($inputFile.FullName)
$sizes=@(16,24,32,48,64,128,256)
$blobs=@{}
try {
    foreach($n in ($sizes+384)){
        $target=[Drawing.Bitmap]::new($n,$n,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g=[Drawing.Graphics]::FromImage($target)
        $buffer=[IO.MemoryStream]::new()
        try {
            $g.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $g.PixelOffsetMode=[Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $g.CompositingMode=[Drawing.Drawing2D.CompositingMode]::SourceCopy
            $g.DrawImage($bitmap,0,0,$n,$n)
            $target.Save($buffer,[Drawing.Imaging.ImageFormat]::Png)
            $blobs[$n]=$buffer.ToArray()
        } finally { $buffer.Dispose(); $g.Dispose(); $target.Dispose() }
    }
} finally { $bitmap.Dispose() }
[IO.File]::WriteAllBytes($picture,$blobs[384])
$writer=[IO.BinaryWriter]::new([IO.File]::Create($icon))
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
    $offset=6+16*$sizes.Count
    foreach($n in $sizes){
        $side=[byte]($n -band 255)
        $writer.Write($side); $writer.Write($side); $writer.Write([uint16]0)
        $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$blobs[$n].Length); $writer.Write([uint32]$offset)
        $offset+=$blobs[$n].Length
    }
    foreach($n in $sizes) { $writer.Write([byte[]]$blobs[$n]) }
} finally { $writer.Dispose() }
