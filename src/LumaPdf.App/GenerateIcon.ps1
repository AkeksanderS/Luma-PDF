$ErrorActionPreference = 'Stop'

$assets = Join-Path $PSScriptRoot 'Assets'
New-Item -ItemType Directory -Force -Path $assets | Out-Null
Add-Type -AssemblyName System.Drawing

$bitmap = New-Object System.Drawing.Bitmap 64, 64
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$graphics.Clear([System.Drawing.Color]::Transparent)

$shape = New-Object System.Drawing.Drawing2D.GraphicsPath
$shape.AddArc(2, 2, 18, 18, 180, 90)
$shape.AddArc(44, 2, 18, 18, 270, 90)
$shape.AddArc(44, 44, 18, 18, 0, 90)
$shape.AddArc(2, 44, 18, 18, 90, 90)
$shape.CloseFigure()
$brush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(129, 116, 245))
$graphics.FillPath($brush, $shape)

$pen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, 7)
$pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$graphics.DrawLine($pen, 24, 16, 24, 47)
$graphics.DrawLine($pen, 24, 47, 44, 47)

$iconHandle = $bitmap.GetHicon()
$icon = [System.Drawing.Icon]::FromHandle($iconHandle)
$stream = [System.IO.File]::Create((Join-Path $assets 'LumaPdf.ico'))
$icon.Save($stream)
$stream.Dispose()
$icon.Dispose()
$graphics.Dispose()
$bitmap.Dispose()
$pen.Dispose()
$brush.Dispose()
$shape.Dispose()
