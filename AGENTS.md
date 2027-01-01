# AGENTS.md — ds5haptics-ru

Руководство для ИИ-агентов и разработчиков, работающих с этим репозиторием.

## Обзор проекта

`ds5haptics-ru` — форк [ds5haptics](https://github.com/alvarezdanielroberto-droid/ds5haptics) для Windows (C++17 + C# WinForms), позволяющий использовать PS5 DualSense по Bluetooth как проводной DualSense (нативная гаптика, адаптивные триггеры, динамик, свет) с автоматическим каскадом совместимости **PS5 → PS4 → Xbox 360**, адаптивными курками в режимах PS4/Xbox, тачпадом-мышью и нативным тёмным окном настроек на русском языке.

## Структура репозитория

- `src/main_windows.cpp` — основное Win32/C++17 приложение (`ds5haptics.exe`): режимы PS5/PS4/Xbox, каскад автоопределения, авто-очистка портов `usbip-win2`, `FindFirstChangeNotificationW` для `.ini`, команды CLI (`virtual`, `background`, `stop`, `test`, `test-triggers`, `battery`, `hidhide-setup`).
- `src/hid_device.h` — перечисление DualSense, Win32 HID overlapped I/O (`HidDevice`) и `PreciseClock`.
- `src/touchpad_mouse.h` — тачпад DualSense как мышь в режиме Xbox (движение, скролл двумя пальцами, ЛКМ/ПКМ тапами, настраиваемая чувствительность).
- `src/status_share.h` — обмен живым статусом с окном настроек через `Local\ds5haptics-status`.
- `src/tray_ui.h` — иконка в трее, контекстное меню (статус, подменю смены режима, настройки, лог, автозапуск, выход) и скруглённый оверлей статистики с цветным индикатором заряда.
- `src/profiles.h` — парсер `ds5haptics.ini` (`[general]` и секции игр `[gamename]`), каскад `auto_mode = auto`, deadzone стиков, наследование и приоритет ручных профилей.
- `src/game_presets.h` — встроенная база авто-пресетов по жанрам и генератор параметров адаптивных триггеров DualSense (`fillTriggerEffect`).
- `src/sim_fx.h` — стерео-гаптика и симуляция динамика по звуку игры (с эко-порогом тишины для `battery_saver`).
- `src/virtual_pads.h` — виртуальные USB-контроллеры `VirtualDS4` (с подсчётом `outputs()` и `featureRequests()`), `VirtualXbox360` и круговые мёртвые зоны стиков (`applyStickDeadzone`).
- `src/lang_ru.h` — русская локализация (`table()` и `tableW()`, бинарный поиск).
- `tools/settings/` — модульное C# WinForms окно настроек (`IniHelper.cs`, `Controls.cs`, `SteamNoticeForm.cs`, `NativeSettings.cs`) и скрипт сборки `build-launcher.ps1`.
- `scripts/install.ps1`, `scripts/make-backup.ps1`, `install.bat`, `uninstall.bat`, `setup-hidhide.bat`, `build.bat`, `update.bat`, `make-backup.bat`, `.github/workflows/build.yml` — сборка, обновление, CI и установщик.
- `tests/` — модульные тесты (Linux/CMake).

## Сборка и проверка

### 1. Сборка `ds5haptics.exe` (C++)
```powershell
cmake --build build-local --config Release
```
(Полная сборка с нуля — через `build.bat`.)

### 2. Сборка и проверка `SettingsLauncher.exe` (C#)
```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\settings\build-launcher.ps1 -Force
```
- Автотест сохранения `.ini`: `.\SettingsLauncher.exe --selftest <temp.ini>`
- Снятие скриншотов всех 4 вкладок: `.\SettingsLauncher.exe --capture <dir>`
- Скриншот окна Steam Input: `.\SettingsLauncher.exe --steam-notice <out.png>`

### 3. Рабочая папка установки на локальном ПК
Рабочие бинарники и пользовательский `ds5haptics.ini` находятся в родительской папке `C:\ds5haptics\` (вне git-репозитория). После пересборки копируйте `build-local\ds5haptics.exe` и `SettingsLauncher.exe` в `C:\ds5haptics\`.

## Важные правила и ограничения

1. **Только C# 5.0 в `NativeSettings.cs`:** `build-launcher.ps1` компилирует через Windows PowerShell 5.1 (`Add-Type`, .NET Framework 4.x). **Не используйте** синтаксис C# 6+ (`$"..."`, `?.`, `out var`, `nameof`, expression-bodied members).
2. **Масштабирование DPI в `NativeSettings.cs`:** окно вызывает `SetProcessDPIAware()`. Все координаты, размеры и отступы обязаны проходить через `S(int px)`. После любых правок вёрстки проверяйте результат через `--capture` и просматривайте скриншоты.
3. **Строгая сортировка в `src/lang_ru.h`:** поиск переводов идёт бинарным поиском (`std::strcmp` / `std::wcscmp`). Любые новые строки в `table()` и `tableW()` должны быть строго отсортированы по кодам символов.
4. **Атомарная работа с `ds5haptics.ini`:** `ds5haptics.exe` перечитывает `.ini` каждые 2 секунды и сам дописывает автопрофили. Всегда используйте `IniHelper.WriteAtomic()` и учитывайте, что в файле может быть несколько секций `[general]` (побеждает последняя).
5. **Порядок запуска в `cmdVirtual` (`src/main_windows.cpp`):** значок в трее (`tray.start`), `LiveStatusShare` (`Local\ds5haptics-status`) и `--steam-notice` должны запускаться **до** цикла ожидания DualSense (`if (opt.wait)`) и **до** `attachVirtual()`, чтобы интерфейс был доступен сразу с момента старта.
6. **Аппаратное ограничение DualSense:** 5 индикаторов игрока под тачпадом физически только белые (не RGB). Цветная индикация заряда (зелёный / жёлтый / красный) реализуется в оверлее статистики и в окне настроек.
