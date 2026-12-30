Add-Type -AssemblyName System.Drawing
$directory = Join-Path $PSScriptRoot '../Assets/icons'
New-Item -ItemType Directory -Force -Path $directory | Out-Null

function New-Canvas {
    $script:bitmap = [System.Drawing.Bitmap]::new(192, 192)
    $script:graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.ScaleTransform(1.5, 1.5)
}
function Fill-Shape($path, $light, $dark, $outline) {
    $brush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        [System.Drawing.RectangleF]::new(20, 12, 88, 106),
        [System.Drawing.ColorTranslator]::FromHtml($light),
        [System.Drawing.ColorTranslator]::FromHtml($dark), 25)
    $pen = [System.Drawing.Pen]::new([System.Drawing.ColorTranslator]::FromHtml($outline), 2)
    $graphics.FillPath($brush, $path)
    $graphics.DrawPath($pen, $path)
    $brush.Dispose()
    $pen.Dispose()
    $path.Dispose()
}
function Save-Canvas($name) {
    $bitmap.Save((Join-Path $directory $name), [System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose()
    $bitmap.Dispose()
}
function Draw-RoundedBox($x, $y, $w, $h, $radius, $light, $dark, $outline) {
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $d = 2 * $radius
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc(($x + $w - $d), $y, $d, $d, 270, 90)
    $path.AddArc(($x + $w - $d), ($y + $h - $d), $d, $d, 0, 90)
    $path.AddArc($x, ($y + $h - $d), $d, $d, 90, 90)
    $path.CloseFigure()
    Fill-Shape $path $light $dark $outline
}

New-Canvas
$path = [System.Drawing.Drawing2D.GraphicsPath]::new()
$path.AddPolygon([System.Drawing.PointF[]]@(
    [System.Drawing.PointF]::new(54, 18), [System.Drawing.PointF]::new(74, 18),
    [System.Drawing.PointF]::new(74, 30), [System.Drawing.PointF]::new(86, 43),
    [System.Drawing.PointF]::new(86, 106), [System.Drawing.PointF]::new(79, 114),
    [System.Drawing.PointF]::new(49, 114), [System.Drawing.PointF]::new(42, 106),
    [System.Drawing.PointF]::new(42, 43), [System.Drawing.PointF]::new(54, 30)))
Fill-Shape $path '#bcefff' '#2587b8' '#215776'
$brush = [System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#2b627d'))
$graphics.FillRectangle($brush, 52, 12, 24, 10)
$brush.Dispose()
$brush = [System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#e1f4fa'))
$graphics.FillRectangle($brush, 43, 61, 42, 22)
$brush.Dispose()
$pen = [System.Drawing.Pen]::new([System.Drawing.ColorTranslator]::FromHtml('#5598b5'), 2)
$graphics.DrawLine($pen, 49, 48, 49, 57)
$graphics.DrawLine($pen, 49, 91, 49, 103)
$graphics.DrawLine($pen, 51, 72, 76, 72)
$pen.Dispose()
Save-Canvas 'water.png'

New-Canvas
$graphics.TranslateTransform(64, 64)
$graphics.RotateTransform(-28)
$graphics.TranslateTransform(-64, -64)
$path = [System.Drawing.Drawing2D.GraphicsPath]::new()
$path.AddBezier(15, 70, 15, 36, 44, 31, 69, 33)
$path.AddBezier(69, 33, 99, 34, 114, 45, 114, 65)
$path.AddBezier(114, 65, 114, 83, 95, 92, 63, 94)
$path.AddBezier(63, 94, 33, 96, 15, 89, 15, 70)
$path.CloseFigure()
Fill-Shape $path '#f5cb77' '#b46728' '#76451f'
$pen = [System.Drawing.Pen]::new([System.Drawing.ColorTranslator]::FromHtml('#f9d991'), 5)
foreach ($x in @(36, 55, 74, 93)) {
    $graphics.DrawBezier($pen, $x, 43, ($x - 6), 49, ($x - 8), 57, ($x - 9), 65)
}
$pen.Dispose()
Save-Canvas 'bread.png'

New-Canvas
$path = [System.Drawing.Drawing2D.GraphicsPath]::new()
$path.AddArc(48, 9, 32, 25, 180, 180)
$path.AddLine(80, 21, 80, 34)
$path.AddLine(80, 34, 48, 34)
$path.CloseFigure()
Fill-Shape $path '#70766f' '#343b35' '#29312b'
$path = [System.Drawing.Drawing2D.GraphicsPath]::new()
$path.AddBezier(28, 52, 29, 22, 43, 21, 64, 21)
$path.AddBezier(64, 21, 85, 21, 99, 22, 100, 52)
$path.AddLine(100, 52, 104, 100)
$path.AddBezier(104, 100, 104, 114, 94, 117, 64, 117)
$path.AddBezier(64, 117, 34, 117, 24, 114, 24, 100)
$path.CloseFigure()
Fill-Shape $path '#748075' '#303c36' '#26312a'
$path = [System.Drawing.Drawing2D.GraphicsPath]::new()
$path.AddArc(34, 64, 60, 16, 180, 90)
$path.AddArc(78, 64, 16, 16, 270, 90)
$path.AddArc(78, 93, 16, 16, 0, 90)
$path.AddArc(34, 93, 16, 16, 90, 90)
$path.CloseFigure()
Fill-Shape $path '#647266' '#354239' '#253028'
$pen = [System.Drawing.Pen]::new([System.Drawing.ColorTranslator]::FromHtml('#a3a99a'), 2)
$graphics.DrawLine($pen, 38, 77, 90, 77)
$pen.Dispose()
Save-Canvas 'backpack.png'

New-Canvas
Draw-RoundedBox 45 23 38 25 7 '#b4b1a7' '#4a4b49' '#343431'
Draw-RoundedBox 16 37 96 65 10 '#ed5c50' '#9b1e22' '#681d20'
Draw-RoundedBox 22 43 84 53 7 '#ef5148' '#b32b2c' '#8d2224'
$brush = [System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#f5eee4'))
$graphics.FillRectangle($brush, 58, 51, 12, 36)
$graphics.FillRectangle($brush, 46, 63, 36, 12)
$brush.Dispose()
Save-Canvas 'firstaid.png'

New-Canvas
$graphics.TranslateTransform(64, 64)
$graphics.RotateTransform(12)
$graphics.TranslateTransform(-64, -64)
Draw-RoundedBox 39 10 50 108 7 '#555b62' '#171c22' '#0d1116'
Draw-RoundedBox 43 22 42 79 3 '#6cb9ea' '#244b86' '#23384c'
$pen = [System.Drawing.Pen]::new([System.Drawing.ColorTranslator]::FromHtml('#b2d8ef'), 2)
$graphics.DrawLine($pen, 49, 65, 75, 29)
$pen.Dispose()
Save-Canvas 'phone.png'

New-Canvas
$graphics.TranslateTransform(64, 64)
$graphics.RotateTransform(-12)
$graphics.TranslateTransform(-64, -64)
Draw-RoundedBox 77 9 8 40 3 '#555e63' '#23272b' '#171a1c'
Draw-RoundedBox 34 36 61 78 7 '#596268' '#252b2e' '#151a1d'
Draw-RoundedBox 42 45 45 23 3 '#88a69a' '#3b5f52' '#263d35'
$pen = [System.Drawing.Pen]::new([System.Drawing.ColorTranslator]::FromHtml('#788187'), 2)
foreach ($y in @(79, 85, 91, 97, 103)) { $graphics.DrawLine($pen, 44, $y, 84, $y) }
$pen.Dispose()
Save-Canvas 'radio.png'

New-Canvas
$graphics.TranslateTransform(64, 64)
$graphics.RotateTransform(35)
$graphics.TranslateTransform(-64, -64)
Draw-RoundedBox 59 43 11 67 3 '#d7d9d4' '#848b88' '#575d5b'
Draw-RoundedBox 66 83 11 9 2 '#c6c9c4' '#7b817e' '#575d5b'
Draw-RoundedBox 66 98 11 9 2 '#c6c9c4' '#7b817e' '#575d5b'
Draw-RoundedBox 44 19 41 35 13 '#dce0db' '#858c89' '#555d59'
$brush = [System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#353a37'))
$graphics.FillEllipse($brush, 57, 27, 15, 13)
$brush.Dispose()
Save-Canvas 'keys.png'
