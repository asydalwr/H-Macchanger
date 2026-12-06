#Requires -Version 5.1
param(
    [string]$InstallDir = (Split-Path -Parent $MyInvocation.MyCommand.Path)
)

$ErrorActionPreference = 'Stop'

$startMenuDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\H-Macchanger"
if (Test-Path $startMenuDir) {
    Remove-Item -Path $startMenuDir -Recurse -Force -ErrorAction SilentlyContinue
}

$desktopShortcut = Join-Path ([Environment]::GetFolderPath('Desktop')) "H-Macchanger.lnk"
if (Test-Path $desktopShortcut) {
    Remove-Item -Path $desktopShortcut -Force -ErrorAction SilentlyContinue
}

$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\H-Macchanger"
if (Test-Path $uninstallKey) {
    Remove-Item -Path $uninstallKey -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "Removing program files from $InstallDir..."
Get-ChildItem -Path $InstallDir -Exclude "Uninstall-LocalMacStudio.ps1" | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "H-Macchanger uninstalled. User database and logs under %LocalAppData%\H-Macchanger were preserved." -ForegroundColor Yellow
