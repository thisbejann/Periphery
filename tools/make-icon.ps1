<#
Renders the logo in src/Periphery.App/Themes/Logo.xaml into src/Periphery.App/Assets/Periphery.ico
(PNG-compressed entries at every size Windows asks for). Re-run after changing the logo.
#>
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase

$root = Split-Path $PSScriptRoot -Parent
$xaml = Join-Path $root 'src/Periphery.App/Themes/Logo.xaml'
$out = Join-Path $root 'src/Periphery.App/Assets/Periphery.ico'
New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null

$dict = [System.Windows.Markup.XamlReader]::Parse([IO.File]::ReadAllText($xaml))
$logo = $dict['LogoImage']

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$pngs = foreach ($size in $sizes) {
    $visual = New-Object System.Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()
    $dc.DrawImage($logo, (New-Object System.Windows.Rect(0, 0, $size, $size)))
    $dc.Close()
    $bmp = New-Object System.Windows.Media.Imaging.RenderTargetBitmap($size, $size, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($visual)
    $enc = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $ms = New-Object IO.MemoryStream
    $enc.Save($ms)
    , $ms.ToArray()
}

# ICONDIR, then one ICONDIRENTRY per image, then the PNG payloads.
$fs = [IO.File]::Create($out)
$w = New-Object IO.BinaryWriter($fs)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $w.Write([byte]$s); $w.Write([byte]$s); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($png in $pngs) { $w.Write($png) }
$w.Close()
"wrote $out ($($sizes -join ', ') px)"
