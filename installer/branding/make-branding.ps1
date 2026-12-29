<#
    Renders the setup images from the logo in the repo (src/Gym.UI/Themes/logo-*.png): the wizard images (PNG, the
    night colours), the small top-right images and deniz.ico.
    Runs on Windows PowerShell 5.1 (WPF, STA) on the CI runner:
      powershell -NoProfile -File installer/branding/make-branding.ps1 -RepoDir . -OutDir artifacts/branding
#>
param(
    [Parameter(Mandatory = $true)][string]$RepoDir,
    [Parameter(Mandatory = $true)][string]$OutDir
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase

$RepoDir = (Resolve-Path $RepoDir).Path
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$OutDir = (Resolve-Path $OutDir).Path

# The logo cut-outs of the app: the hat with the Arabic name, and the hat alone for anything up to 48 px.
function Get-Picture([string]$Name) {
    $file = Join-Path $RepoDir "src\Gym.UI\Themes\$Name.png"
    [Windows.Media.Imaging.BitmapFrame]::Create((New-Object Uri($file)), [Windows.Media.Imaging.BitmapCreateOptions]::None,
        [Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
}
$full = Get-Picture 'logo-full'
$hat = Get-Picture 'logo-hat'

function Get-Color([string]$Hex) { [Windows.Media.ColorConverter]::ConvertFromString($Hex) }
function Get-Brush([string]$Hex) {
    $brush = New-Object Windows.Media.SolidColorBrush(Get-Color $Hex)
    $brush.Freeze()
    $brush
}

$panel = Get-Brush '#12100E'
$line = Get-Brush '#9E7B23'

# Draws the picture centred in the given rectangle, keeping its aspect ratio.
function Add-Picture($Context, $Picture, [double]$X, [double]$Y, [double]$Width, [double]$Height) {
    $scale = [Math]::Min($Width / $Picture.PixelWidth, $Height / $Picture.PixelHeight)
    $w = $Picture.PixelWidth * $scale
    $h = $Picture.PixelHeight * $scale
    $Context.DrawImage($Picture, (New-Object Windows.Rect(($X + ($Width - $w) / 2), ($Y + ($Height - $h) / 2), $w, $h)))
}

function New-Visual {
    $visual = New-Object Windows.Media.DrawingVisual
    [Windows.Media.RenderOptions]::SetBitmapScalingMode($visual, [Windows.Media.BitmapScalingMode]::HighQuality)
    $visual
}

function Save-Png([Windows.Media.Visual]$Visual, [int]$Width, [int]$Height, [string]$Name) {
    $bitmap = New-Object Windows.Media.Imaging.RenderTargetBitmap($Width, $Height, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($Visual)
    $encoder = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = New-Object IO.MemoryStream
    $encoder.Save($stream)
    $bytes = $stream.ToArray()
    if ($Name) { [IO.File]::WriteAllBytes((Join-Path $OutDir $Name), $bytes) }
    , $bytes   # one byte[] object, not a stream of bytes
}

# Wizard image (left side of the first and last page): the night ground, a gold line, the logo.
function New-WizardImage([int]$Width, [int]$Height) {
    $visual = New-Visual
    $dc = $visual.RenderOpen()
    $gradient = New-Object Windows.Media.LinearGradientBrush((Get-Color '#26211A'), (Get-Color '#0D0B09'), 90.0)
    $dc.DrawRectangle($gradient, $null, (New-Object Windows.Rect(0, 0, $Width, $Height)))
    $accent = New-Object Windows.Media.LinearGradientBrush((Get-Color '#D4AF37'), (Get-Color '#9E7B23'), 0.0)
    $dc.DrawRectangle($accent, $null, (New-Object Windows.Rect(0, 0, $Width, [Math]::Max(2, $Height / 160))))
    $size = $Width * 0.8
    Add-Picture $dc $full (($Width - $size) / 2) ($Height * 0.26) $size $size
    $dc.Close()
    [void](Save-Png $visual $Width $Height "wizard-${Width}x${Height}.png")
}

# Small image (top right of the inner pages) and the icon sizes: the logo on its dark tile with a gold edge.
function New-Tile([int]$Size, [string]$Name) {
    $visual = New-Visual
    $dc = $visual.RenderOpen()
    $radius = $Size * 0.2
    $border = New-Object Windows.Media.Pen($line, [Math]::Max(1.0, $Size / 64))
    $inset = $border.Thickness / 2
    $dc.DrawRoundedRectangle($panel, $border, (New-Object Windows.Rect($inset, $inset, ($Size - 2 * $inset), ($Size - 2 * $inset))), $radius, $radius)
    $picture = if ($Size -le 48) { $hat } else { $full }
    $pad = if ($Size -le 48) { $Size * 0.08 } else { $Size * 0.11 }
    Add-Picture $dc $picture $pad $pad ($Size - 2 * $pad) ($Size - 2 * $pad)
    $dc.Close()
    Save-Png $visual $Size $Size $Name
}

foreach ($size in @(@(202, 386), @(269, 515), @(336, 643), @(430, 824))) { New-WizardImage $size[0] $size[1] }
foreach ($size in 58, 77, 97, 124, 159) { [void](New-Tile $size "small-$size.png") }

# deniz.ico: PNG-compressed entries (Windows Vista and later).
$iconSizes = 16, 24, 32, 48, 64, 256
$images = @()
foreach ($size in $iconSizes) { $images += , (New-Tile $size $null) }
$icon = New-Object IO.MemoryStream
$writer = New-Object IO.BinaryWriter($icon)
$writer.Write([UInt16]0); $writer.Write([UInt16]1); $writer.Write([UInt16]$iconSizes.Count)
$offset = 6 + 16 * $iconSizes.Count
for ($i = 0; $i -lt $iconSizes.Count; $i++) {
    $dimension = $iconSizes[$i] % 256   # 0 means 256
    $writer.Write([byte]$dimension); $writer.Write([byte]$dimension); $writer.Write([byte]0); $writer.Write([byte]0)
    $writer.Write([UInt16]1); $writer.Write([UInt16]32)
    $writer.Write([UInt32]$images[$i].Length); $writer.Write([UInt32]$offset)
    $offset += $images[$i].Length
}
foreach ($image in $images) { $writer.Write([byte[]]$image) }
$writer.Flush()
[IO.File]::WriteAllBytes((Join-Path $OutDir 'deniz.ico'), $icon.ToArray())

Get-ChildItem $OutDir | ForEach-Object { Write-Host ('{0,-24} {1,8:N0} bytes' -f $_.Name, $_.Length) }
