param(
    [string]$Output = '',
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
if (-not $Output) { $Output = Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'SettingsLauncher.exe' }
if (Test-Path -LiteralPath $Output) {
    if ($Force) { Remove-Item -LiteralPath $Output -Force }
    else { throw 'Output file already exists; pass -Force or choose a different output path.' }
}
$sources = @(
    (Join-Path $PSScriptRoot 'IniHelper.cs'),
    (Join-Path $PSScriptRoot 'Controls.cs'),
    (Join-Path $PSScriptRoot 'SteamNoticeForm.cs'),
    (Join-Path $PSScriptRoot 'NativeSettings.cs')
)
Add-Type -Path $sources -ReferencedAssemblies 'System.Windows.Forms.dll','System.Drawing.dll','System.Core.dll' -OutputAssembly $Output -OutputType WindowsApplication
Write-Output "Built: $Output"
