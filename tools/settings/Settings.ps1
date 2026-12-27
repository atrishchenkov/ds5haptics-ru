param([string]$IniPath = '', [switch]$SelfTest, [switch]$SmokeTest)
Set-StrictMode -Version 2
$ErrorActionPreference = 'Stop'

# Only edits the last occurrence in [general], preserving comments and game profiles.
function Set-GeneralValues([string]$Text, [System.Collections.IDictionary]$Values) {
    $sections = [regex]::Matches($Text, '(?m)^\s*\[([^\]\r\n]+)\][^\r\n]*(?:\r?\n|$)')
    $general = @($sections | Where-Object { $_.Groups[1].Value.Trim() -ieq 'general' })
    if ($general.Count -ne 1) { throw 'В файле должен быть ровно один раздел [general].' }
    $start = $general[0].Index + $general[0].Length
    $end = $Text.Length
    foreach ($section in $sections) { if ($section.Index -ge $start) { $end = $section.Index; break } }
    $body = $Text.Substring($start, $end - $start)
    $newline = if ($Text.Contains("`r`n")) { "`r`n" } else { "`n" }
    foreach ($name in $Values.Keys) {
        $pattern = '(?im)^(\s*' + [regex]::Escape($name) + '\s*=\s*)[^\r\n]*'
        $matches = [regex]::Matches($body, $pattern)
        if ($matches.Count) {
            $m = $matches[$matches.Count - 1]
            $suffix = ''
            if ($m.Value -match '(\s+[#;].*)$') { $suffix = $Matches[1] }
            $line = $m.Groups[1].Value + [string]$Values[$name] + $suffix
            $body = $body.Remove($m.Index, $m.Length).Insert($m.Index, $line)
        } else {
            if ($body.Length -gt 0 -and -not $body.EndsWith("`n")) { $body += $newline }
            $body += "$name = $($Values[$name])$newline"
        }
    }
    return $Text.Substring(0, $start) + $body + $Text.Substring($end)
}
function Get-GeneralValue([string]$Text, [string]$Name, [string]$Default) {
    $section = [regex]::Match($Text, '(?ims)^\s*\[general\][^\r\n]*\r?\n(.*?)(?=^\s*\[|\z)')
    if (-not $section.Success) { throw 'Раздел [general] не найден.' }
    $values = [regex]::Matches($section.Groups[1].Value, '(?im)^\s*' + [regex]::Escape($Name) + '\s*=\s*([^\r\n#;]*)')
    if ($values.Count) { return $values[$values.Count - 1].Groups[1].Value.Trim() }
    return $Default
}
if ($SelfTest) {
    $sample = "# test`r`n[general]`r`nhaptics = 1`r`nlight_brightness = 100`r`n[game]`r`nhaptics = 2`r`n"
    $result = Set-GeneralValues $sample ([ordered]@{ haptics='0.9'; battery_saver='yes' })
    if ((Get-GeneralValue $result 'haptics' '1') -ne '0.9' -or -not $result.Contains("[game]`r`nhaptics = 2") -or -not $result.Contains('battery_saver = yes')) { throw 'Проверка сохранения не пройдена.' }
    'Проверка сохранения пройдена.'; exit 0
}
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
if (-not $IniPath) { $IniPath = Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'ds5haptics.ini' }
if (-not (Test-Path -LiteralPath $IniPath -PathType Leaf)) { [System.Windows.Forms.MessageBox]::Show("Не найден файл настроек: $IniPath", 'Настройки DualSense') | Out-Null; exit 1 }
$text = [IO.File]::ReadAllText($IniPath, [Text.Encoding]::UTF8)
$form = New-Object Windows.Forms.Form
$form.Text = 'Настройки DualSense'
$form.StartPosition = 'CenterScreen'
$form.ClientSize = New-Object Drawing.Size(570, 650)
$form.MinimumSize = New-Object Drawing.Size(580, 500)
$form.Font = New-Object Drawing.Font('Segoe UI', 9)
$form.AutoScroll = $true
$tip = New-Object Windows.Forms.ToolTip
$y = 16
$controls = [ordered]@{}
function Add-Label([string]$Text, [int]$X, [int]$Y, [int]$Width, [int]$Height = 24) {
    $label = New-Object Windows.Forms.Label
    $label.Text = $Text; $label.SetBounds($X, $Y, $Width, $Height); $form.Controls.Add($label)
    return $label
}
function Add-Number([string]$Key, [string]$Title, [decimal]$Min, [decimal]$Max, [decimal]$Step, [int]$Decimals, [string]$Default, [string]$Help) {
    $null = Add-Label $Title 18 $script:y 335
    $box = New-Object Windows.Forms.NumericUpDown
    $box.Minimum = $Min; $box.Maximum = $Max; $box.Increment = $Step; $box.DecimalPlaces = $Decimals
    $n = [decimal]::Parse((Get-GeneralValue $script:text $Key $Default), [Globalization.CultureInfo]::InvariantCulture)
    $box.Value = [Math]::Max($Min, [Math]::Min($Max, $n)); $box.SetBounds(385, $script:y, 135, 25)
    $script:form.Controls.Add($box); $script:tip.SetToolTip($box, $Help); $script:controls[$Key] = $box; $script:y += 35
}
function Add-Check([string]$Key, [string]$Title, [string]$Default, [string]$Help) {
    $box = New-Object Windows.Forms.CheckBox
    $box.Text = $Title; $box.SetBounds(18, $script:y, 510, 25)
    $box.Checked = (Get-GeneralValue $script:text $Key $Default) -in @('yes','true','1','si','sí')
    $script:form.Controls.Add($box); $script:tip.SetToolTip($box, $Help); $script:controls[$Key] = $box; $script:y += 31
}
$null = Add-Label 'Общие настройки для всех игр' 18 $y 500 26
$y += 32
Add-Number 'light_brightness' 'Яркость подсветки, %' 0 100 5 0 '100' '0 — выключить подсветку.'
Add-Number 'haptics' 'Сила вибрации, множитель' 0 10 0.1 1 '1' '1,0 — обычная сила; 0 — выключить.'
Add-Number 'speaker' 'Громкость динамика, множитель' 0 10 0.1 1 '1' '1,0 — обычная громкость.'
Add-Number 'sensitivity' 'Чувствительность к ударам' 1 10 1 0 '5' 'Для вибрации от звука в режимах PS4 и Xbox.'
Add-Number 'low_battery' 'Предупреждать о заряде, %' 0 95 5 0 '15' '0 — не предупреждать.'
Add-Check 'battery_saver' 'Экономить заряд в тишине' 'yes' 'Не отправлять звук и вибрацию, пока они отсутствуют.'
Add-Check 'simulated_haptics' 'Создавать вибрацию из звука игры' 'yes' 'Действует в режимах PS4 и Xbox.'
Add-Check 'auto_xbox' 'Автоматически выбирать совместимый режим' 'yes' 'Для игр, не использующих DualSense.'
Add-Check 'shake' 'Переключать режим встряхиванием геймпада' 'yes' 'Режим может сохраниться в профиле игры.'
Add-Check 'voice' 'Голосовые уведомления' 'yes' 'Сообщать о режиме и низком заряде через динамик геймпада.'
Add-Check 'restore_audio' 'Возвращать прежние устройства звука Windows' 'yes' 'Если Windows выбрала устройство геймпада.'
Add-Check 'dsx_mods' 'Поддержка модов DSX (экспериментально)' 'no' 'Не запускайте DSX одновременно.'
Add-Check 'simulated_speaker' 'Звук игры через динамик геймпада (экспериментально)' 'no' 'Действует в режимах PS4 и Xbox.'
Add-Check 'fast_haptics' 'Быстрая передача вибрации (экспериментально)' 'no' 'На некоторых геймпадах вибрация может пропасть.'
$null = Add-Label 'Настройки отдельных игр могут переопределять общие значения.' 18 $y 520 34
$y += 38
$save = New-Object Windows.Forms.Button
$save.Text = 'Сохранить'; $save.SetBounds(290, $y, 110, 32); $form.Controls.Add($save)
$cancel = New-Object Windows.Forms.Button
$cancel.Text = 'Закрыть'; $cancel.SetBounds(410, $y, 110, 32); $cancel.Add_Click({ $form.Close() }); $form.Controls.Add($cancel)
$initial = @{}
foreach ($key in $controls.Keys) {
    $control = $controls[$key]
    $initial[$key] = if ($control -is [Windows.Forms.CheckBox]) { [string]$control.Checked } else { $control.Value.ToString([Globalization.CultureInfo]::InvariantCulture) }
}
$save.Add_Click({
    try {
        $values = [ordered]@{}
        foreach ($key in $controls.Keys) {
            $control = $controls[$key]
            if ($control -is [Windows.Forms.CheckBox]) {
                if ([string]$control.Checked -ne $initial[$key]) { $values[$key] = if ($control.Checked) { 'yes' } else { 'no' } }
            } else {
                $value = $control.Value.ToString([Globalization.CultureInfo]::InvariantCulture)
                if ($value -ne $initial[$key]) { $values[$key] = $value }
            }
        }
        if ($values.Count -eq 0) { [Windows.Forms.MessageBox]::Show('Нет изменений для сохранения.', 'Настройки DualSense') | Out-Null; return }
        # Re-read so game profiles written while the window was open are retained.
        $bytes = [IO.File]::ReadAllBytes($IniPath)
        $bom = $bytes.Length -ge 3 -and $bytes[0] -eq 239 -and $bytes[1] -eq 187 -and $bytes[2] -eq 191
        $current = [IO.File]::ReadAllText($IniPath, [Text.Encoding]::UTF8)
        $updated = Set-GeneralValues $current $values
        [IO.File]::WriteAllText($IniPath, $updated, (New-Object Text.UTF8Encoding($bom)))
        foreach ($key in $values.Keys) {
            $control = $controls[$key]
            $initial[$key] = if ($control -is [Windows.Forms.CheckBox]) { [string]$control.Checked } else { $control.Value.ToString([Globalization.CultureInfo]::InvariantCulture) }
        }
        [Windows.Forms.MessageBox]::Show('Настройки сохранены. Приложение применит их автоматически.', 'Настройки DualSense') | Out-Null
    } catch { [Windows.Forms.MessageBox]::Show($_.Exception.Message, 'Не удалось сохранить настройки', 'OK', 'Error') | Out-Null }
})
if ($SmokeTest) {
    $timer = New-Object Windows.Forms.Timer
    $timer.Interval = 250
    $timer.Add_Tick({ $timer.Stop(); $form.Close() })
    $form.Add_Shown({ $timer.Start() })
}
[void]$form.ShowDialog()
if ($SmokeTest) { 'Окно создано и закрыто успешно.' }
