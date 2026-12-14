# Renders src\Tidybyte\Resources\LogoMark.xaml into src\Tidybyte\Assets\tidybyte.ico
# (16-256 px, PNG frames) plus a 512 px PNG for README/website use.
# Usage (from the Tidybyte folder):  powershell -STA -File tools\make-icon.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase

$root   = Split-Path $PSScriptRoot -Parent
$src    = Join-Path $root 'src\Tidybyte\Resources\LogoMark.xaml'
$assets = Join-Path $root 'src\Tidybyte\Assets'
New-Item -ItemType Directory -Force $assets | Out-Null

$dict  = [Windows.Markup.XamlReader]::Parse([IO.File]::ReadAllText($src))
$image = $dict['LogoMark']

function Get-LogoPng([int]$size) {
    $visual = New-Object Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()
    $dc.DrawImage($image, (New-Object Windows.Rect 0, 0, $size, $size))
    $dc.Close()
    $rtb = New-Object Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $rtb.Render($visual)
    $enc = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($rtb))
    $ms = New-Object IO.MemoryStream
    $enc.Save($ms)
    return ,$ms.ToArray()
}

# ICO: header + directory + PNG frames (supported by Windows Vista and later).
$sizes  = 16, 20, 24, 32, 40, 48, 64, 128, 256
$frames = $sizes | ForEach-Object { ,(Get-LogoPng $_) }
$ms = New-Object IO.MemoryStream
$w  = New-Object IO.BinaryWriter $ms
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$frames[$i].Length); $w.Write([uint32]$offset)
    $offset += $frames[$i].Length
}
foreach ($f in $frames) { $w.Write($f) }
$w.Flush()
[IO.File]::WriteAllBytes((Join-Path $assets 'tidybyte.ico'), $ms.ToArray())
[IO.File]::WriteAllBytes((Join-Path $assets 'tidybyte-512.png'), (Get-LogoPng 512))
Write-Host "Wrote $assets\tidybyte.ico and tidybyte-512.png"
