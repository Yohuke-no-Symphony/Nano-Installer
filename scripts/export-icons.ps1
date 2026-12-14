#Requires -Version 7.2
$ErrorActionPreference = 'Stop'
if (!$IsMacOS) { throw 'sips and iconutil are required on macOS' }
$dir = Join-Path $PSScriptRoot '../assets'
$temp = [IO.Directory]::CreateTempSubdirectory('nano-icons-')
try
{
    $iconset = $temp.CreateSubdirectory('NanoInstaller.iconset')
    $sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256, 512, 1024)
    foreach ($size in $sizes)
    {
        & /usr/bin/sips -z $size $size (Join-Path $dir 'NanoInstaller.Source.png') --out (Join-Path $dir "NanoInstaller-$size.png") | Out-Null
        if ($LASTEXITCODE) { throw "Failed to write $size" }
    }
    foreach ($base in 16,32,128,256,512)
    {
        Copy-Item (Join-Path $dir "NanoInstaller-$base.png") (Join-Path $iconset.FullName "icon_$( $base )x$base.png")
        Copy-Item (Join-Path $dir "NanoInstaller-$($base*2).png") (Join-Path $iconset.FullName "icon_$( $base )x$base@2x.png")
    }
    & /usr/bin/iconutil -c icns $iconset.FullName -o (Join-Path $dir 'NanoInstaller.icns')
    if ($LASTEXITCODE) { throw 'ICNS encoding failed' }
    $frames = @($sizes | Where-Object { $_ -le 256 })
    $writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $dir 'NanoInstaller.ico')))
    try
    {
        $writer.Write([int]65536)
        $writer.Write([uint16]$frames.Count)
        $offset = 6 + 16 * $frames.Count
        foreach ($size in $frames)
        {
            $length = (Get-Item (Join-Path $dir "NanoInstaller-$size.png")).Length
            $writer.Write([int](257 * ($size % 256)))
            $writer.Write([int]2097153)
            $writer.Write([uint32]$length)
            $writer.Write([uint32]$offset)
            $offset += $length
        }
        foreach ($size in $frames)
        {
            $writer.Write([IO.File]::ReadAllBytes((Join-Path $dir "NanoInstaller-$size.png")))
        }
    }
    finally { $writer.Dispose() }
}
finally { $temp.Delete($true) }
