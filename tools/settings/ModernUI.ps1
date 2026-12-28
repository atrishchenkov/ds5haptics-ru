Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
if (-not $IniPath) { $IniPath = Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'ds5haptics.ini' }
if (-not (Test-Path -LiteralPath $IniPath -PathType Leaf)) { [Windows.Forms.MessageBox]::Show("Не найден файл настроек: $IniPath", 'Настройки DualSense') | Out-Null; exit 1 }
if ($SmokeTest) {
    $testIni = [IO.Path]::GetTempFileName()
    [IO.File]::Copy($IniPath, $testIni, $true)
    $IniPath = $testIni
}
$text = [IO.File]::ReadAllText($IniPath, [Text.Encoding]::UTF8)
$ink = [Drawing.Color]::FromArgb(28, 38, 57)
$muted = [Drawing.Color]::FromArgb(105, 118, 139)
$accent = [Drawing.Color]::FromArgb(71, 100, 220)
$bg = [Drawing.Color]::FromArgb(245, 247, 251)
$white = [Drawing.Color]::White
$form = New-Object Windows.Forms.Form
$form.Text = 'Настройки DualSense'; $form.StartPosition = 'CenterScreen'
$form.ClientSize = New-Object Drawing.Size(920, 700)
$form.FormBorderStyle = 'FixedSingle'; $form.MaximizeBox = $false
$form.Font = New-Object Drawing.Font('Segoe UI', 9)
$form.BackColor = $bg
$side = New-Object Windows.Forms.Panel
$side.SetBounds(0, 0, 205, 700); $side.BackColor = [Drawing.Color]::FromArgb(27, 38, 66); $form.Controls.Add($side)
function Label($Parent, [string]$Text, [int]$X, [int]$Y, [int]$W, [int]$H, [float]$Size, $Color, [bool]$Bold = $false) {
    $c = New-Object Windows.Forms.Label
    $c.Text = $Text; $c.SetBounds($X, $Y, $W, $H); $c.ForeColor = $Color
    $style = if ($Bold) { [Drawing.FontStyle]::Bold } else { [Drawing.FontStyle]::Regular }
    $c.Font = New-Object Drawing.Font('Segoe UI', $Size, $style); $Parent.Controls.Add($c); return $c
}
$null = Label $side 'DUALSENSE' 22 30 165 27 13 $white $true
$null = Label $side 'Настройки' 23 62 165 26 10 ([Drawing.Color]::FromArgb(167, 182, 214))
$null = Label $side 'ПРИЛОЖЕНИЕ' 23 125 165 20 8 ([Drawing.Color]::FromArgb(138, 155, 190)) $true
$null = Label $side "Общие настройки`nдля всех игр" 23 612 160 55 9 ([Drawing.Color]::FromArgb(167, 182, 214))
$header = Label $form 'Основное' 239 27 650 38 20 $ink $true
$subtitle = Label $form 'Вибрация, подсветка и заряд' 241 71 640 25 10 $muted
$pages = @{}; $nav = @{}; $controls = [ordered]@{}; $initial = @{}; $ypos = @{}
$names = @('Основное', 'Игры и звук', 'Дополнительно')
$descriptions = @('Вибрация, подсветка и заряд', 'Совместимость и звук геймпада', 'Системные и экспериментальные функции')
for ($i = 0; $i -lt $names.Count; $i++) {
    $name = $names[$i]
    $page = New-Object Windows.Forms.Panel
    $page.SetBounds(228, 111, 667, 500); $page.AutoScroll = $true; $page.BackColor = $bg; $page.Visible = $false; $form.Controls.Add($page)
    $pages[$name] = $page; $ypos[$name] = 4
    $button = New-Object Windows.Forms.Button
    $button.Text = '   ' + $name; $button.TextAlign = 'MiddleLeft'; $button.FlatStyle = 'Flat'; $button.FlatAppearance.BorderSize = 0
    $button.ForeColor = [Drawing.Color]::FromArgb(210, 221, 242); $button.BackColor = $side.BackColor
    $button.Font = New-Object Drawing.Font('Segoe UI', 10); $button.SetBounds(12, (155 + $i * 47), 181, 41); $button.Tag = $name
    $side.Controls.Add($button); $nav[$name] = $button
    $button.Add_Click({
        foreach ($n in $names) { $pages[$n].Visible = $false; $nav[$n].BackColor = $side.BackColor; $nav[$n].ForeColor = [Drawing.Color]::FromArgb(210, 221, 242) }
        $n = [string]$this.Tag; $pages[$n].Visible = $true; $nav[$n].BackColor = [Drawing.Color]::FromArgb(57, 75, 120); $nav[$n].ForeColor = $white
        $header.Text = $n; $subtitle.Text = $descriptions[[Array]::IndexOf($names, $n)]
    })
}
function Card([string]$Page, [int]$Height) {
    $card = New-Object Windows.Forms.Panel
    $card.SetBounds(4, $script:ypos[$Page], 637, $Height); $card.BackColor = $script:white
    $script:pages[$Page].Controls.Add($card); $script:ypos[$Page] += $Height + 10
    return $card
}
function Add-Number([string]$Page, [string]$Key, [string]$Title, [string]$Help, [decimal]$Min, [decimal]$Max, [decimal]$Step, [int]$Decimals, [string]$Default, [int]$Factor, [decimal]$DisplayScale = 1) {
    $card = Card $Page 130
    $null = Label $card $Title 18 13 450 25 10 $script:ink $true
    $null = Label $card $Help 19 40 595 38 9 $script:muted
    $box = New-Object Windows.Forms.NumericUpDown
    $box.Minimum = $Min; $box.Maximum = $Max; $box.Increment = $Step; $box.DecimalPlaces = $Decimals
    $n = [decimal]::Parse((Get-GeneralValue $script:text $Key $Default), [Globalization.CultureInfo]::InvariantCulture) * $DisplayScale
    $box.Value = [Math]::Max($Min, [Math]::Min($Max, $n)); $box.SetBounds(526, 87, 90, 25); $box.BackColor = [Drawing.Color]::FromArgb(248, 249, 253)
    $card.Controls.Add($box); $script:controls[$Key] = $box
    $slider = New-Object Windows.Forms.TrackBar
    $slider.SetBounds(15, 83, 495, 36); $slider.Minimum = [int]($Min * $Factor); $slider.Maximum = [int]($Max * $Factor)
    $slider.TickStyle = 'None'; $slider.SmallChange = [Math]::Max(1, [int]($Step * $Factor)); $slider.LargeChange = [Math]::Max(1, [int](10 * $Step * $Factor))
    $slider.Value = [int]($box.Value * $Factor); $slider.BackColor = $script:white
    $slider.Tag = @{ Box = $box; Factor = $Factor }; $box.Tag = @{ Slider = $slider; Factor = $Factor; DisplayScale = $DisplayScale }
    $slider.Add_ValueChanged({ $this.Tag.Box.Value = [decimal]$this.Value / $this.Tag.Factor })
    $box.Add_ValueChanged({ $v = [int]($this.Value * $this.Tag.Factor); if ($this.Tag.Slider.Value -ne $v) { $this.Tag.Slider.Value = $v } })
    $card.Controls.Add($slider)
}
function Add-Check([string]$Page, [string]$Key, [string]$Title, [string]$Help, [string]$Default) {
    $card = Card $Page 91
    $box = New-Object Windows.Forms.CheckBox
    $box.Text = $Title; $box.SetBounds(18, 12, 585, 25); $box.ForeColor = $script:ink
    $box.Font = New-Object Drawing.Font('Segoe UI', 10, [Drawing.FontStyle]::Bold)
    $box.Checked = (Get-GeneralValue $script:text $Key $Default) -in @('yes','true','1','si','sí')
    $card.Controls.Add($box); $script:controls[$Key] = $box
    $null = Label $card $Help 38 40 570 40 9 $script:muted
}
Add-Number 'Основное' 'light_brightness' 'Яркость подсветки, %' '0 — выключена; 100 — полная яркость.' 0 100 1 0 '100' 1
Add-Number 'Основное' 'haptics' 'Сила дополнительных эффектов вибрации, %' "100% — обычная сила; 90% — немного слабее; 0% — без эффектов.`nОбычная вибрация в режиме Xbox или PS4 может остаться." 0 1000 1 0 '1' 1 100
Add-Number 'Основное' 'low_battery' 'Предупреждать при заряде, %' 'Например, 15 — предупреждать при 15% и ниже. 0 — отключить.' 0 95 1 0 '15' 1
Add-Check 'Основное' 'battery_saver' 'Экономить заряд во время тишины' 'Не отправлять данные звука и вибрации, пока они отсутствуют.' 'yes'
Add-Check 'Игры и звук' 'auto_xbox' 'Автоматически менять режим для игры' "Если игра поддерживает геймпады, но не использует DualSense,`nвыбирается Xbox или PS4. Иногда игру нужно перезапустить." 'yes'
Add-Number 'Игры и звук' 'auto_wait' 'Время до автоматической смены режима, сек.' 'Засчитывается только время использования геймпада в игре.' 5 600 5 0 '50' 1
Add-Check 'Игры и звук' 'simulated_haptics' 'Добавлять вибрацию от звуков игры' 'В режимах Xbox и PS4 дополняет обычную вибрацию игры.' 'yes'
Add-Number 'Игры и звук' 'sensitivity' 'Как часто звук вызывает сильную вибрацию' "Только в режиме Xbox или PS4 при включённой вибрации от звука.`n1 — только громкие звуки; 10 — почти любые звуки." 1 10 1 0 '5' 1
Add-Number 'Игры и звук' 'speaker' 'Громкость звука игры в динамике, %' "100% — громкость игры; 200% — усиление вдвое; 0% — без звука игры.`nГолосовые подсказки настраиваются отдельно ниже." 0 1000 1 0 '1' 1 100
Add-Check 'Игры и звук' 'max_controller_volume' 'Не снижать громкость по команде игры' 'Использовать максимальный уровень, даже если игра его уменьшает.' 'no'
Add-Check 'Игры и звук' 'shake' 'Менять режим, встряхнув геймпад' 'Переключает Xbox → PS4 → PS5 и запоминает выбор для игры.' 'yes'
Add-Check 'Игры и звук' 'voice' 'Голосовые подсказки геймпада' 'Объявлять смену режима и предупреждать о низком заряде.' 'yes'
Add-Number 'Игры и звук' 'voice_volume' 'Громкость голосовых подсказок' 'От 1 — обычная громкость голоса Windows до 10 — усиление в 10 раз.' 1 10 1 0 '2' 1
Add-Check 'Дополнительно' 'restore_audio' 'Сохранять выбранные колонки и микрофон' 'Возвращать их, если Windows переключилась на геймпад.' 'yes'
Add-Check 'Дополнительно' 'mic_button_stats' 'Открывать статистику кнопкой микрофона' 'Повторное нажатие скрывает окно статистики.' 'yes'
Add-Check 'Дополнительно' 'screen_light' 'Менять цвет подсветки по изображению' 'Подсветка принимает цвет, преобладающий на экране игры.' 'no'
Add-Check 'Дополнительно' 'light_rhythm' 'Пульсация подсветки в такт игре' 'Действует, только когда включён цвет подсветки по изображению.' 'yes'
Add-Check 'Дополнительно' 'dsx_mods' 'Принимать эффекты от модов DSX · опытная функция' "Позволяет совместимым модам управлять курками и подсветкой.`nНе запускайте приложение DSX одновременно." 'yes'
Add-Check 'Дополнительно' 'simulated_speaker' 'Звуки игры из динамика · опытная функция' 'В режимах Xbox и PS4 воспроизводить высокие звуки игры.' 'no'
Add-Check 'Дополнительно' 'speaker_voices' 'Добавить голоса и фон в динамик' 'Работает, только если включены звуки игры из динамика выше.' 'no'
Add-Check 'Дополнительно' 'fast_haptics' 'Быстрая передача вибрации · опытная функция' 'Только Xbox и PS4; на некоторых геймпадах вибрация пропадает.' 'no'
$footer = New-Object Windows.Forms.Panel; $footer.SetBounds(205, 620, 715, 80); $footer.BackColor = $white; $form.Controls.Add($footer)
$status = Label $footer 'В настройках отдельных игр могут быть другие значения.' 31 16 420 43 9 $muted
$save = New-Object Windows.Forms.Button; $save.Text = 'Сохранить'; $save.SetBounds(550, 20, 125, 40)
$save.FlatStyle = 'Flat'; $save.FlatAppearance.BorderSize = 0; $save.BackColor = $accent; $save.ForeColor = $white
$save.Font = New-Object Drawing.Font('Segoe UI', 10, [Drawing.FontStyle]::Bold); $footer.Controls.Add($save)
foreach ($key in $controls.Keys) {
    $control = $controls[$key]
    $initial[$key] = if ($control -is [Windows.Forms.CheckBox]) { [string]$control.Checked } else { $control.Value.ToString([Globalization.CultureInfo]::InvariantCulture) }
    if ($control -is [Windows.Forms.CheckBox]) {
        $control.Add_CheckedChanged({ $status.Text = 'Есть несохранённые изменения.'; $status.ForeColor = $muted })
    } else {
        $control.Add_ValueChanged({ $status.Text = 'Есть несохранённые изменения.'; $status.ForeColor = $muted })
    }
}
$save.Add_Click({
    try {
        # Commit text typed into a number field before comparing or saving it.
        if (-not $form.ValidateChildren()) { throw 'Проверьте введённые значения.' }
        $values = [ordered]@{}
        foreach ($key in $controls.Keys) {
            $control = $controls[$key]
            if ($control -is [Windows.Forms.CheckBox]) {
                if ([string]$control.Checked -ne $initial[$key]) { $values[$key] = if ($control.Checked) { 'yes' } else { 'no' } }
            } else {
                $value = $control.Value.ToString([Globalization.CultureInfo]::InvariantCulture)
                if ($value -ne $initial[$key]) { $values[$key] = ($control.Value / $control.Tag.DisplayScale).ToString([Globalization.CultureInfo]::InvariantCulture) }
            }
        }
        if ($values.Count -eq 0) { $status.Text = 'Нет изменений для сохранения.'; return }
        $bytes = [IO.File]::ReadAllBytes($IniPath)
        $bom = $bytes.Length -ge 3 -and $bytes[0] -eq 239 -and $bytes[1] -eq 187 -and $bytes[2] -eq 191
        $current = [IO.File]::ReadAllText($IniPath, [Text.Encoding]::UTF8)
        [IO.File]::WriteAllText($IniPath, (Set-GeneralValues $current $values), (New-Object Text.UTF8Encoding($bom)))
        foreach ($key in $values.Keys) {
            $control = $controls[$key]
            $initial[$key] = if ($control -is [Windows.Forms.CheckBox]) { [string]$control.Checked } else { $control.Value.ToString([Globalization.CultureInfo]::InvariantCulture) }
        }
        $status.Text = 'Сохранено. Изменения применяются автоматически.'; $status.ForeColor = [Drawing.Color]::FromArgb(31, 129, 94)
    } catch { [Windows.Forms.MessageBox]::Show($_.Exception.Message, 'Не удалось сохранить настройки', 'OK', 'Error') | Out-Null }
})
$pages['Основное'].Visible = $true
$nav['Основное'].BackColor = [Drawing.Color]::FromArgb(57, 75, 120)
$nav['Основное'].ForeColor = $white
if ($SmokeTest) {
    $timer = New-Object Windows.Forms.Timer; $timer.Interval = 250
    $script:smokeFailure = $null
    $timer.Add_Tick({
        try {
            $timer.Stop()
            $nav['Игры и звук'].PerformClick()
            if (-not $pages['Игры и звук'].Visible -or $header.Text -ne 'Игры и звук') { throw 'Не удалось переключить раздел.' }
            $nav['Основное'].PerformClick()
            $controls['light_brightness'].Value = 16
            if ($controls['light_brightness'].Tag.Slider.Value -ne 16) { throw 'Ползунок не обновился.' }
            $controls['speaker'].Value = 120
            $controls['haptics'].Focus() | Out-Null
            $controls['haptics'].Text = '85'
            $oldSaver = $controls['battery_saver'].Checked
            $controls['battery_saver'].Checked = -not $oldSaver
            $save.PerformClick()
            if ((Get-GeneralValue ([IO.File]::ReadAllText($IniPath, [Text.Encoding]::UTF8)) 'light_brightness' '') -ne '16') { throw 'Значение не сохранилось.' }
            if ((Get-GeneralValue ([IO.File]::ReadAllText($IniPath, [Text.Encoding]::UTF8)) 'speaker' '') -ne '1.2') { throw 'Громкость динамика сохранена неверно.' }
            if ((Get-GeneralValue ([IO.File]::ReadAllText($IniPath, [Text.Encoding]::UTF8)) 'haptics' '') -ne '0.85') { throw 'Сила вибрации сохранена неверно.' }
            $wantSaver = if ($oldSaver) { 'no' } else { 'yes' }
            if ((Get-GeneralValue ([IO.File]::ReadAllText($IniPath, [Text.Encoding]::UTF8)) 'battery_saver' '') -ne $wantSaver) { throw 'Настройка экономии заряда не сохранилась.' }
        } catch { $script:smokeFailure = $_.Exception.Message }
        $form.Close()
    })
    $form.Add_Shown({ $timer.Start() })
} elseif ($CaptureDir) {
    [IO.Directory]::CreateDirectory($CaptureDir) | Out-Null
    $timer = New-Object Windows.Forms.Timer; $timer.Interval = 300
    $timer.Add_Tick({
        $timer.Stop()
        $files = @('01-main.png', '02-games-and-sound.png', '03-advanced.png')
        for ($i = 0; $i -lt $names.Count; $i++) {
            $nav[$names[$i]].PerformClick()
            [Windows.Forms.Application]::DoEvents()
            $image = New-Object Drawing.Bitmap($form.Width, $form.Height)
            $form.DrawToBitmap($image, (New-Object Drawing.Rectangle(0, 0, $form.Width, $form.Height)))
            $image.Save((Join-Path $CaptureDir $files[$i]), [Drawing.Imaging.ImageFormat]::Png)
            $image.Dispose()
        }
        $form.Close()
    })
    $form.Add_Shown({ $timer.Start() })
}
[void]$form.ShowDialog()
if ($SmokeTest) { [IO.File]::Delete($testIni); if ($script:smokeFailure) { throw $script:smokeFailure }; 'Проверены окно, разделы, ползунок и сохранение.' }
