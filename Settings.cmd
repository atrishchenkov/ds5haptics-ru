@echo off
start "" powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File "%~dp0tools\settings\Settings.ps1" -IniPath "%~dp0ds5haptics.ini"
