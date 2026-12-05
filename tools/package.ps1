<#
.SYNOPSIS
  Builds the two downloads into dist\:
    DynamicScreenshot-<version>-portable.exe  click and run: one self-contained file, nothing to install
    DynamicScreenshot-<version>-setup.msi     Windows installer: per user, Start menu shortcut, uninstall from Settings
.NOTES
  Needs the .NET SDK and the WiX tool (dotnet tool install --global wix --version 5.0.2).
#>
param([string]$Version = '1.0.0')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'src\DynamicScreenshot.App\DynamicScreenshot.App.csproj'
$publish = Join-Path $root 'artifacts\publish'
$dist = Join-Path $root 'dist'
Remove-Item -Recurse -Force $publish, $dist -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $dist | Out-Null

dotnet publish $project -c Release -r win-x64 --self-contained true -o $publish `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
  -p:DebugType=none -p:Version=$Version
if ($LASTEXITCODE) { throw 'dotnet publish failed' }

Copy-Item (Join-Path $publish 'DynamicScreenshot.exe') (Join-Path $dist "DynamicScreenshot-$Version-portable.exe")

wix build (Join-Path $root 'installer\Package.wxs') -arch x64 `
  -d "Version=$Version" -d "PublishDir=$publish" -d "AppIcon=$(Join-Path $root 'src\DynamicScreenshot.App\Assets\AppIcon.ico')" `
  -o (Join-Path $dist "DynamicScreenshot-$Version-setup.msi")
if ($LASTEXITCODE) { throw 'wix build failed' }

Get-ChildItem $dist -File -Filter 'DynamicScreenshot-*' | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } }
