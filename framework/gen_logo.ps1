Add-Type -AssemblyName System.Drawing

function New-RoundedPath([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-LogoBitmap([int]$Size) {
    $bmp = New-Object System.Drawing.Bitmap($Size, $Size)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = $Size / 256.0
    $paper = [System.Drawing.Color]::FromArgb(237, 233, 224)
    $ink = [System.Drawing.Color]::FromArgb(20, 20, 18)

    $path = New-RoundedPath ([single](24 * $s)) ([single](24 * $s)) ([single](208 * $s)) ([single](208 * $s)) ([single](46 * $s))
    $brush = New-Object System.Drawing.SolidBrush($paper)
    $g.FillPath($brush, $path)

    $font = New-Object System.Drawing.Font("Segoe UI", [single](150 * $s), [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $fmt = New-Object System.Drawing.StringFormat
    $fmt.Alignment = [System.Drawing.StringAlignment]::Center
    $fmt.LineAlignment = [System.Drawing.StringAlignment]::Center
    $rect = New-Object System.Drawing.RectangleF(0, [single](-4 * $s), $Size, $Size)
    $inkBrush = New-Object System.Drawing.SolidBrush($ink)
    $g.DrawString("M", $font, $inkBrush, $rect, $fmt)

    $inkBrush.Dispose(); $fmt.Dispose(); $font.Dispose(); $brush.Dispose(); $path.Dispose(); $g.Dispose()
    return $bmp
}

$dir = Join-Path $PSScriptRoot "Assets"
New-Item -ItemType Directory -Force $dir | Out-Null

$master = New-LogoBitmap 256
$master.Save((Join-Path $dir "logo.png"), [System.Drawing.Imaging.ImageFormat]::Png)

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$entries = @()
foreach ($sz in $sizes) {
    if ($sz -eq 256) { $bmp = $master } else { $bmp = New-LogoBitmap $sz }
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    if ($sz -ne 256) { $bmp.Dispose() }
    $entries += , @($sz, $ms.ToArray())
    $ms.Dispose()
}
$master.Dispose()

$icoPath = Join-Path $PSScriptRoot "Meddle.ico"
$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
foreach ($e in $entries) {
    $sz = $e[0]; $data = $e[1]
    $bw.Write([byte]($(if ($sz -eq 256) { 0 } else { $sz })))
    $bw.Write([byte]($(if ($sz -eq 256) { 0 } else { $sz })))
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$data.Length); $bw.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($e in $entries) { $bw.Write($e[1]) }
$bw.Close(); $fs.Close()
"wrote logo.png + Meddle.ico ($((Get-Item $icoPath).Length) bytes)"

$ico = New-Object System.Drawing.Icon($icoPath)
"ico ok: $($ico.Width)x$($ico.Height)"
$ico.Dispose()
