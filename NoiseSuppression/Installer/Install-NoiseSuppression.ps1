<#
.SYNOPSIS
    Installs or removes the Noise Suppression plugin for Lenovo Legion Toolkit.

.DESCRIPTION
    Copies NoiseSuppression.dll to %LOCALAPPDATA%\LenovoLegionToolkit\Plugins\NoiseSuppression,
    where every Lenovo Legion Toolkit build with plugin support (2.38 and later) loads it.
    The plugin is per user: no administrator rights are needed.

    Legion Toolkit must be closed while installing, because it locks loaded plugins.

.PARAMETER Uninstall
    Removes the plugin. Its settings and cached files (Plugins\Configs\NoiseSuppression)
    are removed too unless -KeepData is given.

.PARAMETER KeepData
    With -Uninstall, keeps the plugin's settings and cached AISpeech control library.

.PARAMETER Source
    Folder that contains NoiseSuppression.dll. Defaults to this script's folder.
#>
[CmdletBinding()]
param(
    [switch]$Uninstall,
    [switch]$KeepData,
    [string]$Source = $PSScriptRoot
)

$ErrorActionPreference = 'Stop'

$appData = Join-Path $env:LOCALAPPDATA 'LenovoLegionToolkit'
$pluginDir = Join-Path $appData 'Plugins\NoiseSuppression'
$dllName = 'NoiseSuppression.dll'

function Test-LltRunning {
    Get-Process -ErrorAction SilentlyContinue |
        Where-Object { $_.ProcessName -in @('Lenovo Legion Toolkit', 'LenovoLegionToolkit') }
}

if (Test-LltRunning) {
    Write-Host 'Lenovo Legion Toolkit is running. Close it (right-click the tray icon > Exit) and run this again.' -ForegroundColor Yellow
    exit 2
}

if ($Uninstall) {
    if (Test-Path $pluginDir) {
        Remove-Item -LiteralPath $pluginDir -Recurse -Force
        Write-Host "Removed $pluginDir"
    } else {
        Write-Host 'The Noise Suppression plugin is not installed.'
    }

    if (-not $KeepData) {
        # Settings (plugin.json) and the cached control library, from GetPluginStoragePath("NoiseSuppression").
        $configDir = Join-Path $appData 'Plugins\Configs\NoiseSuppression'
        if (Test-Path $configDir) {
            Remove-Item -LiteralPath $configDir -Recurse -Force
            Write-Host "Removed $configDir"
        }
    }

    Write-Host 'Done. The microphone keeps its current AISpeech mode; change it in Lenovo Vantage if needed.'
    exit 0
}

$dll = Join-Path $Source $dllName
if (-not (Test-Path $dll)) {
    Write-Host "$dllName was not found next to this script ($Source)." -ForegroundColor Red
    exit 1
}

if (-not (Test-Path $appData)) {
    Write-Host 'Lenovo Legion Toolkit has not been run for this user yet. The plugin will be installed anyway and loads the next time Legion Toolkit starts.' -ForegroundColor Yellow
}

New-Item -ItemType Directory -Force -Path $pluginDir | Out-Null
Copy-Item -LiteralPath $dll -Destination (Join-Path $pluginDir $dllName) -Force

$version = (Get-Item (Join-Path $pluginDir $dllName)).VersionInfo.FileVersion
Write-Host "Installed Noise Suppression plugin $version to $pluginDir" -ForegroundColor Green

if (-not (Get-Service -Name 'AISpeechService' -ErrorAction SilentlyContinue)) {
    Write-Host 'Note: the AISpeech audio service is not installed on this PC, so the plugin will report that noise suppression is unavailable.' -ForegroundColor Yellow
} elseif (-not (Test-Path 'C:\ProgramData\Lenovo\Vantage\Addins\SmartNoiseCancelledAddin')) {
    Write-Host 'Note: Lenovo Vantage''s noise cancelling add-in was not found. The plugin needs its AispeechSDK.dll once; install Lenovo Vantage, open its Audio page, then start Legion Toolkit.' -ForegroundColor Yellow
}

Write-Host 'Start Lenovo Legion Toolkit to use it.'
