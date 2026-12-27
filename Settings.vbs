Option Explicit
Dim shell, fso, root, scriptPath, iniPath, command
Set shell = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")
root = fso.GetParentFolderName(WScript.ScriptFullName)
scriptPath = fso.BuildPath(root, "tools\settings\Settings.ps1")
iniPath = fso.BuildPath(root, "ds5haptics.ini")
command = "powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File " & Chr(34) & scriptPath & Chr(34) & " -IniPath " & Chr(34) & iniPath & Chr(34)
shell.Run command, 0, False
