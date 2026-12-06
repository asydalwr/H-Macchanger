#Requires -Version 5.1
param()

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$sln = Join-Path $repoRoot "LocalMacStudio.slnx"
$appProj = Join-Path $repoRoot "src\LocalMacStudio.App\LocalMacStudio.App.csproj"
$iconPath = Join-Path $repoRoot "src\LocalMacStudio.App\Assets\app.ico"
$releaseOut = Join-Path $repoRoot "artifacts\Release\win-x64"
$installerOut = Join-Path $repoRoot "artifacts\Installer"
$setupExeOut = Join-Path $repoRoot "artifacts\setup.exe"
$setupVersionedOut = Join-Path $repoRoot "artifacts\H-Macchanger-Setup-v1.0.0.exe"

if (-not (Test-Path $iconPath)) {
    Write-Host "0. Generating application icon..." -ForegroundColor Cyan
    & (Join-Path $PSScriptRoot "Generate-AppIcon.ps1") -OutputPath $iconPath
}

Write-Host "1. Restoring packages from local cache..." -ForegroundColor Cyan
dotnet restore $sln --source "$env:USERPROFILE\.nuget\packages"
if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed." }

Write-Host "2. Running automated tests..." -ForegroundColor Cyan
dotnet run --project (Join-Path $repoRoot "tests\LocalMacStudio.Tests\LocalMacStudio.Tests.csproj") --no-restore -c Release
if ($LASTEXITCODE -ne 0) { throw "Automated tests failed." }

Write-Host "3. Publishing Release build ($releaseOut)..." -ForegroundColor Cyan
if (Test-Path $releaseOut) { Remove-Item $releaseOut -Recurse -Force }
dotnet publish $appProj --no-restore -c Release -o $releaseOut
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

Write-Host "4. Packaging Windows Installer bundle ($installerOut)..." -ForegroundColor Cyan
if (Test-Path $installerOut) { Remove-Item $installerOut -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $installerOut "app") -Force | Out-Null
Copy-Item -Path (Join-Path $releaseOut "*") -Destination (Join-Path $installerOut "app") -Recurse -Force
Copy-Item -Path (Join-Path $PSScriptRoot "Install-LocalMacStudio.ps1") -Destination $installerOut -Force
Copy-Item -Path (Join-Path $PSScriptRoot "Install-LocalMacStudio.cmd") -Destination $installerOut -Force
Copy-Item -Path (Join-Path $PSScriptRoot "Uninstall-LocalMacStudio.ps1") -Destination $installerOut -Force
Copy-Item -Path (Join-Path $repoRoot "README.md") -Destination $installerOut -Force
Copy-Item -Path (Join-Path $repoRoot "README.ar.md") -Destination $installerOut -Force
Copy-Item -Path (Join-Path $repoRoot "LICENSE") -Destination $installerOut -Force

$zipPath = Join-Path $repoRoot "artifacts\H-Macchanger-v1.0.0-win-x64-Installer.zip"
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
Compress-Archive -Path (Join-Path $installerOut "*") -DestinationPath $zipPath

Write-Host "5. Building standalone setup.exe ($setupExeOut)..." -ForegroundColor Cyan
$payloadZip = Join-Path $repoRoot "artifacts\payload.zip"
if (Test-Path $payloadZip) { Remove-Item $payloadZip -Force }

$payloadStage = Join-Path $repoRoot "artifacts\_payload_stage"
if (Test-Path $payloadStage) { Remove-Item $payloadStage -Recurse -Force }
New-Item -ItemType Directory -Path $payloadStage -Force | Out-Null
Copy-Item -Path (Join-Path $releaseOut "*") -Destination $payloadStage -Recurse -Force
Copy-Item -Path (Join-Path $repoRoot "README.md") -Destination $payloadStage -Force
Copy-Item -Path (Join-Path $repoRoot "README.ar.md") -Destination $payloadStage -Force
Copy-Item -Path (Join-Path $repoRoot "LICENSE") -Destination $payloadStage -Force
Compress-Archive -Path (Join-Path $payloadStage "*") -DestinationPath $payloadZip

$cscPath = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$fwDir = Split-Path -Parent $cscPath
if (-not (Test-Path $cscPath)) {
    throw "csc.exe not found at $cscPath"
}

$setupCs = Join-Path $PSScriptRoot "SetupProgram.cs"
& $cscPath /nologo /optimize+ /target:winexe /platform:x64 `
    /out:$setupExeOut `
    /win32icon:$iconPath `
    "/resource:$payloadZip,LocalMacStudio.Payload.zip" `
    "/resource:$iconPath,LocalMacStudio.App.ico" `
    "/r:$fwDir\System.dll" `
    "/r:$fwDir\System.Drawing.dll" `
    "/r:$fwDir\System.Windows.Forms.dll" `
    "/r:$fwDir\System.IO.Compression.dll" `
    "/r:$fwDir\System.IO.Compression.FileSystem.dll" `
    $setupCs

if ($LASTEXITCODE -ne 0) { throw "Failed to compile setup.exe." }

Copy-Item -Path $setupExeOut -Destination $setupVersionedOut -Force
Remove-Item $payloadStage -Recurse -Force
Remove-Item $payloadZip -Force

Write-Host "Done! Release: $releaseOut" -ForegroundColor Green
Write-Host "Standalone Installer: $setupExeOut" -ForegroundColor Green
Write-Host "Versioned Installer:  $setupVersionedOut" -ForegroundColor Green
Write-Host "Installer ZIP:        $zipPath" -ForegroundColor Green
