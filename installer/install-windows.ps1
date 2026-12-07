<#
.SYNOPSIS
    Instalador oficial do Gerador de Diplomas para Windows (sem necessidade de privilégios de administrador).
.DESCRIPTION
    Instala o aplicativo em %LOCALAPPDATA%\Programs\GeradorDiplomas, configura o ícone oficial,
    cria atalhos no Menu Iniciar e na Área de Trabalho e registra o aplicativo em
    "Aplicativos Instalados" (Adicionar ou Remover Programas) do Windows.
#>
[CmdletBinding()]
param(
    [string]$PublishDir = "",
    [switch]$NoDesktopShortcut
)

$ErrorActionPreference = "Stop"

$AppName        = "Gerador de Diplomas"
$AppKey         = "GeradorDiplomas"
$AppVersion     = "2.0.0"
$Publisher      = "Gerador de Diplomas"
$ExeName        = "GeradorDiplomas.exe"

$ScriptDir      = Split-Path -Parent $MyInvocation.MyCommand.Path
$RepoRoot       = Split-Path -Parent $ScriptDir

if ([string]::IsNullOrWhiteSpace($PublishDir)) {
    $PublishDir = Join-Path $RepoRoot "publish"
}

if (-not (Test-Path (Join-Path $PublishDir $ExeName))) {
    throw "Executável '$ExeName' não encontrado em '$PublishDir'. Compile antes com: dotnet publish GeradorDiplomas.csproj -c Release -r win-x64 --self-contained false -o publish"
}

$InstallDir = Join-Path $env:LOCALAPPDATA "Programs\$AppKey"
Write-Host "=== Instalando $AppName v$AppVersion ===" -ForegroundColor Cyan
Write-Host "Destino: $InstallDir"

# Encerra eventual instância em execução antes de substituir binários
Get-Process -Name "GeradorDiplomas" -ErrorAction SilentlyContinue | ForEach-Object {
    Write-Host "Encerrando instância em execução (PID $($_.Id))..." -ForegroundColor Yellow
    Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 600
}

New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null

# Copia arquivos publicados
Copy-Item -Path (Join-Path $PublishDir "*") -Destination $InstallDir -Recurse -Force

# Garante ícone .ico na pasta instalada para os atalhos e Painel de Controle
$IconSource = Join-Path $RepoRoot "Assets\app_icon.ico"
$IconTarget = Join-Path $InstallDir "app_icon.ico"
if (Test-Path $IconSource) {
    Copy-Item -Path $IconSource -Destination $IconTarget -Force
}

$ExePath = Join-Path $InstallDir $ExeName
$IconLocation = if (Test-Path $IconTarget) { "$IconTarget,0" } else { "$ExePath,0" }

# Gera script desinstalador na própria pasta instalada
$UninstallScriptPath = Join-Path $InstallDir "uninstall.ps1"
$UninstallScriptTemplate = @'
$ErrorActionPreference = "SilentlyContinue"
Get-Process -Name "GeradorDiplomas" -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400

$startMenu = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\__APP_NAME__.lnk"
$desktop   = Join-Path ([Environment]::GetFolderPath('Desktop')) "__APP_NAME__.lnk"

if (Test-Path $startMenu) { Remove-Item $startMenu -Force }
if (Test-Path $desktop)   { Remove-Item $desktop -Force }

Remove-Item "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\__APP_KEY__" -Recurse -Force

# Agenda remoção da pasta de instalação após o término deste script
$installDir = "__INSTALL_DIR__"
Start-Process -FilePath "cmd.exe" -ArgumentList "/c timeout /t 2 /nobreak >nul & rmdir /s /q `"$installDir`"" -WindowStyle Hidden
'@
$UninstallScriptContent = $UninstallScriptTemplate.
    Replace("__APP_NAME__", $AppName).
    Replace("__APP_KEY__", $AppKey).
    Replace("__INSTALL_DIR__", $InstallDir)
Set-Content -Path $UninstallScriptPath -Value $UninstallScriptContent -Encoding UTF8

# Cria atalhos via WScript.Shell
$WshShell = New-Object -ComObject WScript.Shell

$StartMenuDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$StartMenuLnk = Join-Path $StartMenuDir "$AppName.lnk"
$ShortcutSM = $WshShell.CreateShortcut($StartMenuLnk)
$ShortcutSM.TargetPath       = $ExePath
$ShortcutSM.WorkingDirectory = $InstallDir
$ShortcutSM.IconLocation     = $IconLocation
$ShortcutSM.Description      = "Emissão de Diplomas, Controle de Histórico e Integração JACAD"
$ShortcutSM.Save()
Write-Host "[OK] Atalho criado no Menu Iniciar: $StartMenuLnk" -ForegroundColor Green

if (-not $NoDesktopShortcut) {
    $DesktopDir = [Environment]::GetFolderPath("Desktop")
    $DesktopLnk = Join-Path $DesktopDir "$AppName.lnk"
    $ShortcutDT = $WshShell.CreateShortcut($DesktopLnk)
    $ShortcutDT.TargetPath       = $ExePath
    $ShortcutDT.WorkingDirectory = $InstallDir
    $ShortcutDT.IconLocation     = $IconLocation
    $ShortcutDT.Description      = "Emissão de Diplomas, Controle de Histórico e Integração JACAD"
    $ShortcutDT.Save()
    Write-Host "[OK] Atalho criado na Área de Trabalho: $DesktopLnk" -ForegroundColor Green
}

# Calcula tamanho aproximado em KB para o registro do Windows
$SizeKB = [int][Math]::Ceiling(((Get-ChildItem -Path $InstallDir -Recurse -File | Measure-Object -Property Length -Sum).Sum / 1KB))

# Registra no Adicionar ou Remover Programas (escopo do usuário atual)
$UninstallRegPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$AppKey"
New-Item -Path $UninstallRegPath -Force | Out-Null
New-ItemProperty -Path $UninstallRegPath -Name "DisplayName"     -Value $AppName                                                                                     -PropertyType String -Force | Out-Null
New-ItemProperty -Path $UninstallRegPath -Name "DisplayVersion"  -Value $AppVersion                                                                                  -PropertyType String -Force | Out-Null
New-ItemProperty -Path $UninstallRegPath -Name "Publisher"       -Value $Publisher                                                                                   -PropertyType String -Force | Out-Null
New-ItemProperty -Path $UninstallRegPath -Name "InstallLocation" -Value $InstallDir                                                                                  -PropertyType String -Force | Out-Null
New-ItemProperty -Path $UninstallRegPath -Name "DisplayIcon"     -Value $IconLocation                                                                                -PropertyType String -Force | Out-Null
New-ItemProperty -Path $UninstallRegPath -Name "UninstallString" -Value "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$UninstallScriptPath`"" -PropertyType String -Force | Out-Null
New-ItemProperty -Path $UninstallRegPath -Name "EstimatedSize"   -Value $SizeKB                                                                                      -PropertyType DWord  -Force | Out-Null
New-ItemProperty -Path $UninstallRegPath -Name "NoModify"        -Value 1                                                                                            -PropertyType DWord  -Force | Out-Null
New-ItemProperty -Path $UninstallRegPath -Name "NoRepair"        -Value 1                                                                                            -PropertyType DWord  -Force | Out-Null

Write-Host "[OK] Registrado em Aplicativos Instalados do Windows." -ForegroundColor Green
Write-Host ""
Write-Host "Instalação concluída com sucesso!" -ForegroundColor Cyan
Write-Host "Executável: $ExePath"
