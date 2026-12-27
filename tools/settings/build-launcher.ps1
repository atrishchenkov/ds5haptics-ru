param([string]$Output = '')
$ErrorActionPreference = 'Stop'
if (-not $Output) { $Output = Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'SettingsLauncher.exe' }
if (Test-Path -LiteralPath $Output) { throw 'Output file already exists; choose a different output path.' }
Add-Type -Path (Join-Path $PSScriptRoot 'Launcher.cs') -ReferencedAssemblies 'System.Windows.Forms.dll' -OutputAssembly $Output -OutputType WindowsApplication
Write-Output "Built: $Output"
