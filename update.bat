@echo off
setlocal
rem Останавливает ds5haptics, копирует свежие ds5haptics.exe и SettingsLauncher.exe в C:\ds5haptics и запускает снова.
set "DEST=C:\ds5haptics"
set "SRC=%~dp0"

if exist "%DEST%\ds5haptics.exe" (
  echo Stopping running ds5haptics...
  "%DEST%\ds5haptics.exe" stop >nul 2>nul
  timeout /t 2 /nobreak >nul
)
taskkill /F /IM SettingsLauncher.exe >nul 2>nul

if exist "%SRC%build-local\ds5haptics.exe" (
  copy /Y "%SRC%build-local\ds5haptics.exe" "%DEST%\ds5haptics.exe" >nul
) else if exist "%SRC%ds5haptics.exe" (
  copy /Y "%SRC%ds5haptics.exe" "%DEST%\ds5haptics.exe" >nul
)

if exist "%SRC%SettingsLauncher.exe" (
  copy /Y "%SRC%SettingsLauncher.exe" "%DEST%\SettingsLauncher.exe" >nul
)

echo Starting ds5haptics...
"%DEST%\ds5haptics.exe" background
echo Done.
