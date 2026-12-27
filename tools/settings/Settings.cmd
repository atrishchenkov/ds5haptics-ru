@echo off
start "" powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File "%~dp0Settings.ps1" -IniPath "C:\ds5haptics\ds5haptics.ini"
