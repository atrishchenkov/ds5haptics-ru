# Настройки DualSense на русском

Отдельное окно для существующей установки ds5haptics. Не заменяет программу и её локализацию. Окно написано на C# и работает без PowerShell.

Чтобы собрать запуск без окна консоли, из корня проекта выполните:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\settings\build-launcher.ps1
```

Разместите полученный `SettingsLauncher.exe` и `Settings.cmd` рядом с `ds5haptics.exe`. Окно читает `ds5haptics.ini` из этой папки. Для запуска прежней версии окна с нестандартным расположением файла настроек:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File .\tools\settings\Settings.ps1 -IniPath C:\ds5haptics\ds5haptics.ini
```

Окно автоматически сохраняет изменённые пользователем параметры раздела `[general]` после короткой паузы. Профили отдельных игр и остальные параметры остаются в файле. Изменения подхватываются работающим ds5haptics; профили игр могут переопределять общие значения. Перед сохранением файл читается заново, чтобы сохранить изменения профилей.

Окно предназначено для конфигурации с английскими именами параметров, как в текущей русской установке. Испанские имена параметров отдельно не обрабатываются.

Проверка логики сохранения:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\settings\Settings.ps1 -SelfTest
```

Проверка окна, разделов и сохранения на временной копии конфигурации:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File .\tools\settings\Settings.ps1 -IniPath C:\ds5haptics\ds5haptics.ini -SmokeTest
```

Для изображений трёх разделов используйте `-CaptureDir` вместо `-SmokeTest`.
