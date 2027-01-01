# Настройки DualSense на русском

Отдельное нативное окно Windows (C# / WinForms) для `ds5haptics`, работающее без PowerShell и без окна консоли.

## Возможности

- 4 раздела: **Основное**, **Игры и звук**, **Профили игр** (добавление, редактирование и удаление секций `[gamename]`), **Дополнительно**.
- Все параметры `[general]` (включая `mode`, `auto_mode`, `idle_light_off`, `stats_hotkey`, `language`).
- Автосохранение с атомарной записью `ds5haptics.ini` и защитой от повторного запуска (single-instance).
- Быстрые кнопки: **Тест вибрации**, **Открыть лог**, **Сбросить общие**.

## Сборка

Из корня проекта выполните (или запустите `build.bat`, который собирает и `ds5haptics.exe`, и `SettingsLauncher.exe`):

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\settings\build-launcher.ps1 -Force
```

Разместите `SettingsLauncher.exe` рядом с `ds5haptics.exe` — пункт **«Настройки»** в меню значка в трее запускает его напрямую.

## Автотест сохранения

```powershell
.\SettingsLauncher.exe --selftest C:\path\to\copy-ds5haptics.ini
```
