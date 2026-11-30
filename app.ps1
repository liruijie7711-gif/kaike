Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -Name Win -Namespace Native -MemberDefinition '[DllImport("kernel32.dll")] public static extern IntPtr GetConsoleWindow(); [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);'
try { $h = [Native.Win]::GetConsoleWindow(); if ($h -ne [IntPtr]::Zero) { [void][Native.Win]::ShowWindow($h, 0) } } catch {}

$root   = Split-Path -Parent $MyInvocation.MyCommand.Path
$inDir  = Join-Path $root 'input'
$outDir = Join-Path $root 'output'
New-Item -ItemType Directory -Force -Path $inDir, $outDir | Out-Null

$decoderSrc = Join-Path $root 'decoder.cs'
if (-not (Test-Path -LiteralPath $decoderSrc)) {
  [void][System.Windows.Forms.MessageBox]::Show("找不到 decoder.cs，请把完整文件夹放回原处。", '开壳', 'OK', 'Error')
  exit
}
Add-Type -Path $decoderSrc

$cBg     = [System.Drawing.Color]::FromArgb(24, 26, 32)
$cPanel  = [System.Drawing.Color]::FromArgb(32, 35, 43)
$cLine   = [System.Drawing.Color]::FromArgb(48, 52, 62)
$cText   = [System.Drawing.Color]::FromArgb(232, 236, 244)
$cDim    = [System.Drawing.Color]::FromArgb(140, 150, 168)
$cAccent = [System.Drawing.Color]::FromArgb(78, 161, 255)
$cOk     = [System.Drawing.Color]::FromArgb(110, 200, 140)
$cFail   = [System.Drawing.Color]::FromArgb(240, 110, 110)
$cWarn   = [System.Drawing.Color]::FromArgb(240, 190, 90)

$fTitle = New-Object System.Drawing.Font('Microsoft YaHei UI', 14, [System.Drawing.FontStyle]::Bold)
$fSub   = New-Object System.Drawing.Font('Microsoft YaHei UI', 8.5)
$fMain  = New-Object System.Drawing.Font('Microsoft YaHei UI', 9)
$fBtn   = New-Object System.Drawing.Font('Microsoft YaHei UI', 9)

$form = New-Object System.Windows.Forms.Form
$form.Text = '开壳 · ncm 解码'
$form.ClientSize = New-Object System.Drawing.Size(760, 580)
$form.StartPosition = 'Manual'
$form.Location = New-Object System.Drawing.Point(1060, 110)
$form.FormBorderStyle = 'FixedSingle'
$form.MaximizeBox = $false
$form.BackColor = $cBg
$form.ForeColor = $cText
$form.AllowDrop = $true
$icoPath = Join-Path $root 'app.ico'
if (Test-Path -LiteralPath $icoPath) { try { $form.Icon = New-Object System.Drawing.Icon($icoPath) } catch { } }

$lblTitle = New-Object System.Windows.Forms.Label
$lblTitle.Text = '开壳'
$lblTitle.Font = $fTitle
$lblTitle.ForeColor = $cText
$lblTitle.Location = New-Object System.Drawing.Point(22, 16)
$lblTitle.Size = New-Object System.Drawing.Size(400, 32)
$form.Controls.Add($lblTitle)

$lblSub = New-Object System.Windows.Forms.Label
$lblSub.Text = '拆壳，不转码：320k mp3 出来还是 320k，无损 FLAC 出来还是 FLAC'
$lblSub.Font = $fSub
$lblSub.ForeColor = $cDim
$lblSub.Location = New-Object System.Drawing.Point(24, 48)
$lblSub.Size = New-Object System.Drawing.Size(560, 20)
$form.Controls.Add($lblSub)

$drop = New-Object System.Windows.Forms.Panel
$drop.Location = New-Object System.Drawing.Point(24, 78)
$drop.Size = New-Object System.Drawing.Size(712, 86)
$drop.BackColor = $cPanel
$drop.AllowDrop = $true
$drop.BorderStyle = 'None'
$drop.Add_Paint({
    param($s, $e)
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(82, 90, 106), 1)
    $pen.DashStyle = 'Dash'
    $e.Graphics.DrawRectangle($pen, 1, 1, ($s.Width - 3), ($s.Height - 3))
    $pen.Dispose()
  })
$form.Controls.Add($drop)

$lblDrop = New-Object System.Windows.Forms.Label
$lblDrop.Text = '把 .ncm 文件（或整个文件夹）拖到这里'
$lblDrop.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 10)
$lblDrop.ForeColor = $cDim
$lblDrop.TextAlign = 'MiddleCenter'
$lblDrop.Dock = 'Fill'
$lblDrop.AllowDrop = $true
$drop.Controls.Add($lblDrop)

$lblDropHint = New-Object System.Windows.Forms.Label
$lblDropHint.Text = '也可以点下面的「添加文件」'
$lblDropHint.Font = $fSub
$lblDropHint.ForeColor = [System.Drawing.Color]::FromArgb(96, 104, 120)
$lblDropHint.TextAlign = 'MiddleCenter'
$lblDropHint.Dock = 'Bottom'
$lblDropHint.Height = 22
$drop.Controls.Add($lblDropHint)

$list = New-Object System.Windows.Forms.ListView
$list.Location = New-Object System.Drawing.Point(24, 178)
$list.Size = New-Object System.Drawing.Size(712, 300)
$list.View = 'Details'
$list.FullRowSelect = $true
$list.GridLines = $false
$list.BorderStyle = 'FixedSingle'
$list.BackColor = $cPanel
$list.ForeColor = $cText
$list.Font = $fMain
$list.HeaderStyle = 'Nonclickable'
$list.MultiSelect = $false
[void]$list.Columns.Add('文件', 430)
[void]$list.Columns.Add('大小', 90)
[void]$list.Columns.Add('状态', 170)
$list.AllowDrop = $true
$form.Controls.Add($list)

$bar = New-Object System.Windows.Forms.ProgressBar
$bar.Location = New-Object System.Drawing.Point(24, 490)
$bar.Size = New-Object System.Drawing.Size(712, 8)
$bar.Maximum = 1000
$form.Controls.Add($bar)

$lblStatus = New-Object System.Windows.Forms.Label
$lblStatus.Text = '等待添加文件'
$lblStatus.Font = $fSub
$lblStatus.ForeColor = $cDim
$lblStatus.Location = New-Object System.Drawing.Point(24, 504)
$lblStatus.Size = New-Object System.Drawing.Size(420, 20)
$form.Controls.Add($lblStatus)

$lblSum = New-Object System.Windows.Forms.Label
$lblSum.Text = ''
$lblSum.Font = $fSub
$lblSum.ForeColor = $cDim
$lblSum.TextAlign = 'MiddleRight'
$lblSum.Location = New-Object System.Drawing.Point(440, 504)
$lblSum.Size = New-Object System.Drawing.Size(296, 20)
$form.Controls.Add($lblSum)

function New-Btn($text, $x, $w, $accent) {
  $b = New-Object System.Windows.Forms.Button
  $b.Text = $text
  $b.Font = $fBtn
  $b.Size = New-Object System.Drawing.Size($w, 34)
  $b.Location = New-Object System.Drawing.Point($x, 532)
  $b.FlatStyle = 'Flat'
  $b.FlatAppearance.BorderSize = 1
  if ($accent) {
    $b.BackColor = $cAccent
    $b.ForeColor = [System.Drawing.Color]::White
    $b.FlatAppearance.BorderColor = $cAccent
  } else {
    $b.BackColor = $cPanel
    $b.ForeColor = $cText
    $b.FlatAppearance.BorderColor = $cLine
  }
  $form.Controls.Add($b)
  return $b
}

$btnAdd   = New-Btn '添加文件' 24 110 $false
$btnStart = New-Btn '开始解码' 144 130 $true
$btnOpen  = New-Btn '打开输出目录' 284 130 $false
$btnClear = New-Btn '清空列表' 424 110 $false

$script:items = @()
$script:running = $false
$script:total = 0
$script:done = 0
$script:okCount = 0
$script:failCount = 0

function Update-Summary {
  $lblSum.Text = ('共 {0} 个文件 · 解码 {1} 成 {2} 败' -f $script:items.Count, $script:okCount, $script:failCount)
}

function Add-NcmFile($fi) {
  foreach ($it in $script:items) { if ($it.Path -eq $fi.FullName) { return } }
  $row = New-Object System.Windows.Forms.ListViewItem($fi.Name)
  [void]$row.SubItems.Add(('{0:N1} MB' -f ($fi.Length / 1MB)))
  [void]$row.SubItems.Add('等待解码')
  $row.ForeColor = $cText
  [void]$list.Items.Add($row)
  $script:items += [pscustomobject]@{ Path = $fi.FullName; Row = $row; State = 'wait' }
  $list.EnsureVisible($list.Items.Count - 1)
  Update-Summary
  $lblStatus.Text = ('已加入 {0} 个文件，点「开始解码」' -f $script:items.Count)
  $lblStatus.ForeColor = $cDim
}

function Add-NcmPath([string]$p) {
  if (Test-Path -LiteralPath $p -PathType Container) {
    foreach ($f in (Get-ChildItem -LiteralPath $p -Filter *.ncm -Recurse -File -ErrorAction SilentlyContinue)) { Add-NcmFile $f }
  } elseif ($p -match '\.ncm$' -and (Test-Path -LiteralPath $p)) {
    Add-NcmFile (Get-Item -LiteralPath $p)
  }
}

function Pick-Files {
  $dlg = New-Object System.Windows.Forms.OpenFileDialog
  $dlg.Filter = '网易云音乐 (*.ncm)|*.ncm|所有文件 (*.*)|*.*'
  $dlg.Multiselect = $true
  $dlg.Title = '选择 ncm 文件'
  if ($dlg.ShowDialog() -eq 'OK') { foreach ($f in $dlg.FileNames) { Add-NcmPath $f } }
}

$onDragEnter = {
  param($s, $e)
  if ($e.Data.GetDataPresent([System.Windows.Forms.DataFormats]::FileDrop)) { $e.Effect = 'Copy' } else { $e.Effect = 'None' }
}
$onDragDrop = {
  param($s, $e)
  $paths = $e.Data.GetData([System.Windows.Forms.DataFormats]::FileDrop)
  foreach ($p in $paths) { Add-NcmPath $p }
}
foreach ($ctl in @($form, $drop, $lblDrop, $list)) {
  $ctl.Add_DragEnter($onDragEnter)
  $ctl.Add_DragDrop($onDragDrop)
}

function Step-One {
  $item = $null
  foreach ($it in $script:items) { if ($it.State -eq 'wait') { $item = $it; break } }
  if (-not $item) {
    $script:running = $false
    $bar.Value = 1000
    $btnStart.Enabled = $true
    $btnAdd.Enabled = $true
    $lblStatus.Text = ('全部处理完：成功 {0} 个，失败 {1} 个' -f $script:okCount, $script:failCount)
    $lblStatus.ForeColor = if ($script:failCount -gt 0) { $cWarn } else { $cOk }
    Update-Summary
    return
  }

  $item.State = 'do'
  $item.Row.SubItems[2].Text = '解码中...'
  $item.Row.ForeColor = $cAccent
  $lblStatus.Text = ('正在解码：{0}' -f $item.Row.Text)
  $lblStatus.ForeColor = $cDim

  $fmt = $null; $ti = $null; $ar = $null
  $outPath = $null
  try {
    $outPath = [KaiKeDecoder]::Decode($item.Path, $outDir, [ref]$fmt, [ref]$ti, [ref]$ar)
  } catch {
    $item.State = 'fail'
    $item.Row.SubItems[2].Text = '失败'
    $item.Row.ForeColor = $cFail
    $script:failCount++
    $lblStatus.Text = ('失败：{0}（{1}）' -f $item.Row.Text, $_.Exception.Message)
    $lblStatus.ForeColor = $cFail
    $script:done++
    if ($script:total -gt 0) { $bar.Value = [int]([Math]::Min(1000, ($script:done / $script:total) * 1000)) }
    return
  }

  $mb = (Get-Item -LiteralPath $outPath).Length / 1MB
  $item.State = 'ok'
  $item.Row.SubItems[1].Text = ('{0:N1} MB' -f $mb)
  $item.Row.SubItems[2].Text = ('完成 · {0}' -f ([System.IO.Path]::GetExtension($outPath).Trim('.').ToUpper()))
  $item.Row.ForeColor = $cOk
  $script:okCount++

  $script:done++
  if ($script:total -gt 0) { $bar.Value = [int]([Math]::Min(1000, ($script:done / $script:total) * 1000)) }
}

$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 60
$timer.Add_Tick({ if ($script:running) { try { Step-One } catch { } } })

$btnAdd.Add_Click({ Pick-Files })
$btnClear.Add_Click({
    $script:items = @()
    $list.Items.Clear()
    $script:okCount = 0; $script:failCount = 0; $script:done = 0; $script:total = 0
    $bar.Value = 0
    $lblStatus.Text = '等待添加文件'
    $lblStatus.ForeColor = $cDim
    Update-Summary
  })
$btnOpen.Add_Click({ Start-Process explorer.exe $outDir })
$btnStart.Add_Click({
    $pending = @($script:items | Where-Object { $_.State -eq 'wait' })
    if ($pending.Count -eq 0) {
      $lblStatus.Text = '列表里没有待解码的文件'
      $lblStatus.ForeColor = $cWarn
      return
    }
    $script:total = $script:items.Count
    $script:running = $true
    $btnStart.Enabled = $false
    $btnAdd.Enabled = $false
    $timer.Start()
  })

foreach ($f in (Get-ChildItem -LiteralPath $inDir -Filter *.ncm -Recurse -File -ErrorAction SilentlyContinue)) { Add-NcmFile $f }
if ($script:items.Count -gt 0) { $lblStatus.Text = ('input 文件夹里发现 {0} 个 ncm，点「开始解码」' -f $script:items.Count) }

[void]$form.ShowDialog()
