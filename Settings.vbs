Option Explicit
Dim shell, fso, root, command
Set shell = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")
root = fso.GetParentFolderName(WScript.ScriptFullName)
command = Chr(34) & fso.BuildPath(root, "SettingsLauncher.exe") & Chr(34)
shell.Run command, 1, False
