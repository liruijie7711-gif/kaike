Add-Type -AssemblyName System.Drawing

$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$outIco = Join-Path $here 'app.ico'
$preview = Join-Path $here 'docs\icon.png'
$S = 256

function New-Master {
  $bmp = New-Object System.Drawing.Bitmap($S, $S, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = 'AntiAlias'
  $g.InterpolationMode = 'HighQualityBicubic'
  $g.PixelOffsetMode = 'HighQuality'
  $g.TextRenderingHint = 'AntiAliasGridFit'
  $g.Clear([System.Drawing.Color]::Transparent)

  # 圆角矩形路径
  $r = 58
  $path = New-Object System.Drawing.Drawing2D.GraphicsPath
  $path.AddArc(0, 0, $r * 2, $r * 2, 180, 90)
  $path.AddArc($S - $r * 2 - 1, 0, $r * 2, $r * 2, 270, 90)
  $path.AddArc($S - $r * 2 - 1, $S - $r * 2 - 1, $r * 2, $r * 2, 0, 90)
  $path.AddArc(0, $S - $r * 2 - 1, $r * 2, $r * 2, 90, 90)
  $path.CloseFigure()

  $rect = New-Object System.Drawing.Rectangle(0, 0, $S, $S)
  $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(255, 62, 139, 255), [System.Drawing.Color]::FromArgb(255, 122, 90, 248), 45.0)
  $g.FillPath($brush, $path)

  # 顶部高光
  $hi = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(60, 255, 255, 255), [System.Drawing.Color]::FromArgb(0, 255, 255, 255), 90.0)
  $g.FillPath($hi, $path)

  # 音符节点：两个圆头 + 竖杆 + 横梁
  $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 255, 255, 255))
  $soft = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(140, 255, 255, 255))

  # 横梁
  $beam = New-Object System.Drawing.Drawing2D.GraphicsPath
  $beam.AddPolygon(@(
      (New-Object System.Drawing.Point(112, 64)),
      (New-Object System.Drawing.Point(210, 46)),
      (New-Object System.Drawing.Point(210, 82)),
      (New-Object System.Drawing.Point(112, 100))
    ))
  $g.FillPath($white, $beam)

  # 两根竖杆
  $g.FillRectangle($white, 112, 66, 15, 112)
  $g.FillRectangle($white, 195, 52, 15, 112)

  # 两个符头
  $g.FillEllipse($white, 68, 156, 62, 46)
  $g.FillEllipse($white, 151, 142, 62, 46)

  # 右下角“拆封”缺口的小三角，暗示解包
  $tri = New-Object System.Drawing.Drawing2D.GraphicsPath
  $tri.AddPolygon(@(
      (New-Object System.Drawing.Point(196, 196)),
      (New-Object System.Drawing.Point(236, 236)),
      (New-Object System.Drawing.Point(196, 236))
    ))
  $g.FillPath($soft, $tri)

  $g.Dispose()
  return $bmp
}

$master = New-Master
$master.Save($preview, [System.Drawing.Imaging.ImageFormat]::Png)

$sizes = @(256, 128, 64, 48, 32, 16)
$entries = @()
foreach ($sz in $sizes) {
  $bmp = New-Object System.Drawing.Bitmap($sz, $sz, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.InterpolationMode = 'HighQualityBicubic'
  $g.PixelOffsetMode = 'HighQuality'
  $g.SmoothingMode = 'AntiAlias'
  $g.DrawImage($master, 0, 0, $sz, $sz)
  $g.Dispose()
  $ms = New-Object System.IO.MemoryStream
  $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
  $entries += [pscustomobject]@{ Size = $sz; Data = $ms.ToArray() }
  $ms.Dispose()
  $bmp.Dispose()
}

$fs = [System.IO.File]::Create($outIco)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([int16]0)          # reserved
$bw.Write([int16]1)          # type = icon
$bw.Write([int16]$entries.Count)
$offset = 6 + 16 * $entries.Count
foreach ($e in $entries) {
  $dim = if ($e.Size -ge 256) { 0 } else { $e.Size }
  $bw.Write([byte]$dim)
  $bw.Write([byte]$dim)
  $bw.Write([byte]0)
  $bw.Write([byte]0)
  $bw.Write([int16]1)
  $bw.Write([int16]32)
  $bw.Write([int32]$e.Data.Length)
  $bw.Write([int32]$offset)
  $offset += $e.Data.Length
}
foreach ($e in $entries) { $bw.Write($e.Data) }
$bw.Flush(); $bw.Close(); $fs.Close()

"ico 写好: $((Get-Item $outIco).Length) 字节, 含 $($entries.Count) 个尺寸"
