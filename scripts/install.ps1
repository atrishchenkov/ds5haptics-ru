# SPDX-License-Identifier: MPL-2.0
# Instala ds5haptics y lo que necesita (usbip-win2 y HidHide).
# Installs ds5haptics and what it needs (usbip-win2 and HidHide).
# Устанавливает ds5haptics и зависимости (usbip-win2 и HidHide).
$ErrorActionPreference = 'Continue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$ProgressPreference = 'SilentlyContinue'
$root = Split-Path -Parent $PSScriptRoot
$dest = 'C:\ds5haptics'
$inst = Join-Path $root 'instaladores'
$needReboot = $false

$lang = (Get-UICulture).TwoLetterISOLanguageName
$es = $lang -eq 'es'
$ru = $lang -eq 'ru'
function T([string]$textEs, [string]$textEn, [string]$textRu = '') {
    if ($ru -and $textRu) { $textRu }
    elseif ($es) { $textEs }
    else { $textEn }
}

Write-Host '=========================================='
Write-Host (T '  Instalación de ds5haptics' '  ds5haptics setup' '  Установка ds5haptics')
Write-Host '=========================================='
Write-Host ''
Write-Host (T 'Antes de seguir: el DualSense tiene que estar EMPAREJADO por Bluetooth en Windows' 'Before you continue: the DualSense must be PAIRED over Bluetooth in Windows' 'Перед началом: DualSense должен быть СОПРЯЖЁН по Bluetooth в Windows')
Write-Host (T 'y ENCENDIDO (botón PS), sin cable.' 'and TURNED ON (PS button), with no cable.' 'и ВКЛЮЧЁН (кнопка PS), без кабеля.')
Read-Host (T 'Presioná Enter para continuar' 'Press Enter to continue' 'Нажмите Enter для продолжения')

$exe = Join-Path $root 'ds5haptics.exe'
if (-not (Test-Path $exe)) {
    Write-Host (T 'Falta ds5haptics.exe en esta carpeta. Bajá el zip de "Releases" en GitHub, o compilalo con build.bat.' `
                  'ds5haptics.exe is missing from this folder. Download the zip from "Releases" on GitHub, or build it with build.bat.' `
                  'В этой папке нет ds5haptics.exe. Скачайте архив из GitHub или соберите программу через build.bat.') -ForegroundColor Red
    exit 1
}

function Find-Installer([string[]]$patterns) {
    if (-not (Test-Path $inst)) { return $null }
    foreach ($p in $patterns) {
        $f = Get-ChildItem $inst -File | Where-Object { $_.Name -like $p -and $_.Name -notmatch 'arm64' } | Select-Object -First 1
        if ($f) { return $f }
    }
    return $null
}

function Get-Installer([string]$repo, [string[]]$patterns, [string]$label) {
    $ans = Read-Host (T "No está el instalador de $label. ¿Descargarlo ahora de github.com/$repo? [S/n]" `
                        "The $label installer is not here. Download it now from github.com/$repo? [Y/n]" `
                        "Установщик $label не найден. Скачать сейчас с github.com/$repo? [Y/n]")
    if ($ans -match '^(n|no|н|нет)$') { return $null }
    try {
        $rel = Invoke-RestMethod "https://api.github.com/repos/$repo/releases/latest" -Headers @{ 'User-Agent' = 'ds5haptics' }
        $asset = $null
        foreach ($p in $patterns) {
            $asset = $rel.assets | Where-Object { $_.name -like $p -and $_.name -notmatch 'arm64|debug|symbols|pdb' } | Select-Object -First 1
            if ($asset) { break }
        }
        if (-not $asset) { throw (T 'no encontré un instalador para Windows x64' 'no Windows x64 installer found' 'установщик для Windows x64 не найден') }
        New-Item -ItemType Directory -Force $inst | Out-Null
        $out = Join-Path $inst $asset.name
        Write-Host (T "  Bajando $($asset.name) ($($rel.tag_name))..." "  Downloading $($asset.name) ($($rel.tag_name))..." "  Скачивание $($asset.name) ($($rel.tag_name))...")
        Invoke-WebRequest -UseBasicParsing $asset.browser_download_url -OutFile $out
        return Get-Item $out
    } catch {
        Write-Host (T "  No se pudo descargar: $_" "  Download failed: $_" "  Ошибка скачивания: $_") -ForegroundColor Yellow
        Write-Host (T "  Bajalo a mano de https://github.com/$repo/releases" "  Download it yourself from https://github.com/$repo/releases" "  Скачайте вручную с https://github.com/$repo/releases") -ForegroundColor Yellow
        return $null
    }
}

# 1) usbip-win2
$usbipFound = (Get-Command usbip.exe -ErrorAction SilentlyContinue) -or
              (Test-Path "$env:ProgramFiles\USBip\usbip.exe") -or (Test-Path "$env:ProgramFiles\usbip-win2\usbip.exe")
if ($usbipFound) {
    Write-Host (T '[1/5] usbip-win2 ya está instalado.' '[1/5] usbip-win2 is already installed.' '[1/5] usbip-win2 уже установлен.')
} else {
    $f = Find-Installer @('*usbip*x64*.exe', '*usbip*.exe', 'USBip*.exe', '*usbip*.msi')
    if (-not $f) { $f = Get-Installer 'vadimgrn/usbip-win2' @('*x64*.exe', '*.exe', '*x64*.msi', '*.msi') 'usbip-win2' }
    if ($f) {
        Write-Host (T "[1/5] Instalando usbip-win2 ($($f.Name)). Aceptá las opciones por defecto en el asistente..." `
                      "[1/5] Installing usbip-win2 ($($f.Name)). Accept the default options in the wizard..." `
                      "[1/5] Установка usbip-win2 ($($f.Name)). Примите настройки по умолчанию в мастере...")
        Start-Process -FilePath $f.FullName -Wait
        $needReboot = $true
    } else {
        Write-Host (T '[1/5] usbip-win2 no se instaló: sin él no hay mando virtual.' '[1/5] usbip-win2 was not installed: without it there is no virtual controller.' '[1/5] usbip-win2 не установлен: без него виртуальный геймпад не будет работать.') -ForegroundColor Yellow
    }
}

# 2) HidHide
function Find-HidHideCli {
    @("$env:ProgramFiles\Nefarius Software Solutions\HidHide\HidHideCLI.exe",
      "$env:ProgramFiles\Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (Find-HidHideCli) {
    Write-Host (T '[2/5] HidHide ya está instalado.' '[2/5] HidHide is already installed.' '[2/5] HidHide уже установлен.')
} else {
    $f = Find-Installer @('HidHide*x64*.exe', 'HidHide*.exe')
    if (-not $f) { $f = Get-Installer 'nefarius/HidHide' @('HidHide*x64*.exe', 'HidHide*.exe', '*.exe') 'HidHide' }
    if ($f) {
        Write-Host (T "[2/5] Instalando HidHide ($($f.Name))..." "[2/5] Installing HidHide ($($f.Name))..." "[2/5] Установка HidHide ($($f.Name))...")
        Start-Process -FilePath $f.FullName -ArgumentList '/exenoui /qn /norestart' -Wait
        $needReboot = $true
    } else {
        Write-Host (T '[2/5] HidHide no se instaló: los juegos podrían ver dos mandos.' '[2/5] HidHide was not installed: games may see two controllers.' '[2/5] HidHide не установлен: игры могут видеть два геймпада.') -ForegroundColor Yellow
    }
}

# 3) Копирование в C:\ds5haptics
Write-Host (T "[3/5] Copiando el programa a $dest..." "[3/5] Copying the program to $dest..." "[3/5] Копирование программы в $dest...")
if (Test-Path "$dest\ds5haptics.exe") { & "$dest\ds5haptics.exe" stop | Out-Null; Start-Sleep -Seconds 3 }
New-Item -ItemType Directory -Force $dest | Out-Null
$sameDir = (Resolve-Path $root).Path.TrimEnd('\') -ieq (Resolve-Path $dest).Path.TrimEnd('\')
if (-not $sameDir) {
    Copy-Item $exe -Destination $dest -Force
    foreach ($extra in 'SettingsLauncher.exe', 'README.md', 'LICENSE', 'CREDITS.md', 'uninstall.bat', 'setup-hidhide.bat', 'update.bat') {
        $p = Join-Path $root $extra
        if (Test-Path $p) { Copy-Item $p -Destination $dest -Force }
    }
}

# 4) HidHide
Write-Host (T '[4/5] Configurando HidHide...' '[4/5] Setting up HidHide...' '[4/5] Настройка HidHide...')
& "$dest\ds5haptics.exe" hidhide-setup
$hidhideOk = ($LASTEXITCODE -eq 0)

# 5) Автозапуск
Write-Host (T '[5/5] Activando el inicio con Windows...' '[5/5] Enabling start with Windows...' '[5/5] Включение автозапуска с Windows...')
& "$dest\ds5haptics.exe" autostart on

Write-Host ''
Write-Host '=========================================='
Write-Host (T '  Instalación terminada' '  Setup finished' '  Установка завершена') -ForegroundColor Green
Write-Host '=========================================='
if ($needReboot) {
    Write-Host (T 'Se instalaron drivers: REINICIÁ la PC. Al volver, ds5haptics arranca solo.' `
                  'Drivers were installed: RESTART the PC. ds5haptics will start by itself.' `
                  'Были установлены драйверы: ПЕРЕЗАГРУЗИТЕ ПК. После перезагрузки ds5haptics запустится сам.') -ForegroundColor Cyan
    if (-not $hidhideOk) {
        Write-Host (T "Si después los juegos ven dos mandos, ejecutá $dest\setup-hidhide.bat con el mando prendido." `
                      "If games then see two controllers, run $dest\setup-hidhide.bat with the controller on." `
                      "Если игры увидят два геймпада, включите DualSense и запустите $dest\setup-hidhide.bat.") -ForegroundColor Yellow
    }
} else {
    & "$dest\ds5haptics.exe" background | Out-Null
    Write-Host (T 'ds5haptics ya está funcionando: buscá el ícono del mando junto al reloj.' `
                  'ds5haptics is running: look for the controller icon next to the clock.' `
                  'ds5haptics уже запущен: ищите значок геймпада в трее рядом с часами.') -ForegroundColor Cyan
    if (-not $hidhideOk) {
        Write-Host (T "HidHide no quedó configurado del todo: con el mando prendido, ejecutá $dest\setup-hidhide.bat" `
                      "HidHide is not fully set up: with the controller on, run $dest\setup-hidhide.bat" `
                      "HidHide настроен не полностью: включите геймпад и запустите $dest\setup-hidhide.bat") -ForegroundColor Yellow
    }
}
Write-Host (T "Quitar todo: $dest\uninstall.bat" `
              "Remove everything: $dest\uninstall.bat" `
              "Удалить программу: $dest\uninstall.bat")
Write-Host (T 'Si lo cerraste con "Salir", se vuelve a abrir desde el menú Inicio: ds5haptics.' `
              'If you closed it with "Exit", open it again from the Start menu: ds5haptics.' `
              'Если вы закрыли программу через «Выход», откройте её снова из меню Пуск: ds5haptics.')
