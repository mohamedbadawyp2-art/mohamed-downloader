Add-Type -AssemblyName System.Drawing
$proj = "c:\Users\mobad\Downloads\67676767\mohamed-downloader"
$extDir = Join-Path $proj "browser-extension"

function New-MohamedLogoBitmap([int]$sz) {
    $bmp = New-Object System.Drawing.Bitmap($sz, $sz)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit

    # Rounded blue-indigo gradient card
    $rect = New-Object System.Drawing.Rectangle(0, 0, $sz, $sz)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.Color]::FromArgb(255, 14, 165, 233),
        [System.Drawing.Color]::FromArgb(255, 79, 70, 229),
        45.0
    )
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $r = [Math]::Max(4, [int]($sz * 0.24))
    $d = $r * 2
    $path.AddArc(0, 0, $d, $d, 180, 90)
    $path.AddArc($sz - $d, 0, $d, $d, 270, 90)
    $path.AddArc($sz - $d, $sz - $d, $d, $d, 0, 90)
    $path.AddArc(0, $sz - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $g.FillPath($brush, $path)

    # Bold white 'M'
    $fontSize = [float]($sz * 0.54)
    $font = New-Object System.Drawing.Font("Segoe UI", $fontSize, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = [System.Drawing.StringAlignment]::Center
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
    $textRect = New-Object System.Drawing.RectangleF(0, [float](-$sz * 0.03), $sz, $sz)
    $g.DrawString("M", $font, [System.Drawing.Brushes]::White, $textRect, $sf)

    # Emerald download badge in bottom-right (for sizes >= 32)
    if ($sz -ge 32) {
        $bsz = [int]($sz * 0.36)
        $bx = $sz - $bsz - [int]($sz * 0.04)
        $by = $sz - $bsz - [int]($sz * 0.04)
        $bBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 34, 197, 94))
        $g.FillEllipse($bBrush, $bx, $by, $bsz, $bsz)
        $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, [Math]::Max(1.5, [float]($sz * 0.045)))
        $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $cx = $bx + $bsz / 2.0
        $cy = $by + $bsz / 2.0
        $arm = $bsz * 0.22
        $g.DrawLine($pen, $cx, $cy - $arm, $cx, $cy + $arm)
        $g.DrawLine($pen, $cx - $arm * 0.8, $cy + $arm * 0.15, $cx, $cy + $arm)
        $g.DrawLine($pen, $cx + $arm * 0.8, $cy + $arm * 0.15, $cx, $cy + $arm)
    }

    $g.Dispose()
    return $bmp
}

foreach ($s in @(16, 32, 48, 128)) {
    $b = New-MohamedLogoBitmap $s
    $b.Save((Join-Path $extDir "icon$s.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    if ($s -eq 128) {
        $b.Save((Join-Path $proj "public\logo.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    }
    $b.Dispose()
}

# Build PNG-compressed 256x256 + 48x48 + 32x32 + 16x16 valid Windows .ico!
$sizes = @(16, 32, 48, 256)
$pngBuffers = @()
foreach ($s in $sizes) {
    $b = New-MohamedLogoBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBuffers += ,($ms.ToArray())
    $ms.Dispose()
    $b.Dispose()
}

$icoPath = Join-Path $proj "app.ico"
$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0) # reserved
$bw.Write([uint16]1) # type = ICO
$bw.Write([uint16]$sizes.Count)

$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $szByte = if ($sizes[$i] -ge 256) { [byte]0 } else { [byte]$sizes[$i] }
    $bw.Write($szByte)
    $bw.Write($szByte)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$pngBuffers[$i].Length)
    $bw.Write([uint32]$offset)
    $offset += $pngBuffers[$i].Length
}
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $bw.Write($pngBuffers[$i])
}
$bw.Close()
$fs.Close()

# Compile MohamedDownloader.exe with csc.exe!
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$outExe = Join-Path $proj "MohamedDownloader.exe"
$csFile = Join-Path $proj "Launcher.cs"
& $csc /nologo /target:winexe /optimize+ "/win32icon:$icoPath" "/out:$outExe" /r:System.Windows.Forms.dll /r:System.Drawing.dll "$csFile"
if ($LASTEXITCODE -ne 0) { throw "csc failed with $LASTEXITCODE" }
Write-Output "SUCCESS: Built $outExe and icons!"
