param([string]$IniPath = '', [switch]$SelfTest, [switch]$SmokeTest, [string]$CaptureDir = '')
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
. (Join-Path $PSScriptRoot 'ModernUI.ps1')
