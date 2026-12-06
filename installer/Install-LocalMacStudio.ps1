#Requires -Version 5.1
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA "Programs\H-Macchanger"),
    [switch]$CreateDesktopShortcut = $true
)

$ErrorActionPreference = 'Stop'
$sourceDir = Join-Path $PSScriptRoot "app"
if (-not (Test-Path (Join-Path $sourceDir "H-Macchanger.exe"))) {
    throw "Installer payload not found at '$sourceDir'. Run Build-Release.ps1 first."
}

Write-Host "Installing H-Macchanger to: $InstallDir" -ForegroundColor Cyan
New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
Copy-Item -Path (Join-Path $sourceDir "*") -Destination $InstallDir -Recurse -Force
Copy-Item -Path (Join-Path $PSScriptRoot "Uninstall-LocalMacStudio.ps1") -Destination $InstallDir -Force

$exePath = Join-Path $InstallDir "H-Macchanger.exe"
$wsh = New-Object -ComObject WScript.Shell

$startMenuDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\H-Macchanger"
New-Item -ItemType Directory -Path $startMenuDir -Force | Out-Null
$startShortcut = $wsh.CreateShortcut((Join-Path $startMenuDir "H-Macchanger.lnk"))
$startShortcut.TargetPath = $exePath
$startShortcut.WorkingDirectory = $InstallDir
$startShortcut.IconLocation = "$exePath,0"
$startShortcut.Description = "H-Macchanger - Windows Network Adapter & MAC Manager"
$startShortcut.Save()

if ($CreateDesktopShortcut) {
    $desktopShortcut = $wsh.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) "H-Macchanger.lnk"))
    $desktopShortcut.TargetPath = $exePath
    $desktopShortcut.WorkingDirectory = $InstallDir
    $desktopShortcut.IconLocation = "$exePath,0"
    $desktopShortcut.Description = "H-Macchanger"
    $desktopShortcut.Save()
}

$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\H-Macchanger"
New-Item -Path $uninstallKey -Force | Out-Null
Set-ItemProperty -Path $uninstallKey -Name "DisplayName" -Value "H-Macchanger"
Set-ItemProperty -Path $uninstallKey -Name "DisplayVersion" -Value "1.0.0"
Set-ItemProperty -Path $uninstallKey -Name "Publisher" -Value "asydalwr (https://github.com/asydalwr)"
Set-ItemProperty -Path $uninstallKey -Name "URLInfoAbout" -Value "https://github.com/asydalwr"
Set-ItemProperty -Path $uninstallKey -Name "DisplayIcon" -Value "$exePath,0"
Set-ItemProperty -Path $uninstallKey -Name "InstallLocation" -Value $InstallDir
Set-ItemProperty -Path $uninstallKey -Name "UninstallString" -Value "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$InstallDir\Uninstall-LocalMacStudio.ps1`""
Set-ItemProperty -Path $uninstallKey -Name "NoModify" -Value 1 -Type DWord
Set-ItemProperty -Path $uninstallKey -Name "NoRepair" -Value 1 -Type DWord

Write-Host "H-Macchanger installed successfully!" -ForegroundColor Green
Write-Host "Launch from Start Menu -> H-Macchanger, or run: $exePath"
