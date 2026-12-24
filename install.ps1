#requires -version 5.1
<#
.SYNOPSIS
Per-user installer for DesktopTurntable, intended for people and AI agents.

.DESCRIPTION
Copies the prebuilt application from this repository's dist\ directory:
  dist\DesktopTurntable.exe  -> %LOCALAPPDATA%\Programs\DesktopTurntable\
  dist\*.dll                 -> %LOCALAPPDATA%\DesktopTurntable\expansions\
Creates a desktop shortcut and launches the installed application.

No administrator rights, installer framework, network access or .NET SDK is needed.
Re-running the script upgrades the application and bundled plugins idempotently.
Personal data (space.txt, settings, custom plugins, icons and effects) is not removed.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1

.EXAMPLE
# Isolated test: do not create a shortcut and do not launch the application.
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1 `
    -InstallDir "$env:TEMP\dt-test\app" -DataDir "$env:TEMP\dt-test\data" -NoShortcut -NoLaunch
#>
[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\DesktopTurntable'),
    [string]$DataDir = (Join-Path $env:LOCALAPPDATA 'DesktopTurntable'),
    [string]$DistDir = '',
    [switch]$NoPlugins,
    [switch]$NoShortcut,
    [switch]$NoLaunch
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrEmpty($DistDir)) {
    $DistDir = Join-Path $PSScriptRoot 'dist'
}

function Get-NormalizedPath([string]$Path) {
    return [System.IO.Path]::GetFullPath($Path).TrimEnd('\')
}

function Test-SameFileContent([string]$PathA, [string]$PathB) {
    if (-not (Test-Path -LiteralPath $PathB -PathType Leaf)) { return $false }
    $hashA = (Get-FileHash -LiteralPath $PathA -Algorithm SHA256).Hash
    $hashB = (Get-FileHash -LiteralPath $PathB -Algorithm SHA256).Hash
    return ($hashA -eq $hashB)
}

if ([System.Environment]::OSVersion.Platform -ne [System.PlatformID]::Win32NT) {
    throw 'DesktopTurntable is a Windows application; this installer must run on Windows.'
}

$release = $null
try {
    $release = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -ErrorAction Stop).Release
} catch { }
if ($null -eq $release -or [int]$release -lt 528040) {
    throw '.NET Framework 4.8 was not found. Install it from https://dotnet.microsoft.com/download/dotnet-framework/net48 and run this script again.'
}

$DistDir = Get-NormalizedPath $DistDir
$InstallDir = Get-NormalizedPath $InstallDir
$DataDir = Get-NormalizedPath $DataDir
$sourceExe = Join-Path $DistDir 'DesktopTurntable.exe'
if (-not (Test-Path -LiteralPath $sourceExe -PathType Leaf)) {
    throw "dist\DesktopTurntable.exe was not found under $DistDir. Run this script from a complete clone or ZIP of the repository."
}

$targetExe = Join-Path $InstallDir 'DesktopTurntable.exe'
New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null

$exeCopied = $false
if (Test-SameFileContent $sourceExe $targetExe) {
    Write-Host "EXE already up to date: $targetExe"
} else {
    if (Test-Path -LiteralPath $targetExe -PathType Leaf) {
        # Only touch an old copy running from the destination, never an unrelated dev copy.
        $locked = @(Get-Process -Name 'DesktopTurntable' -ErrorAction SilentlyContinue | Where-Object {
            try { $p = $_.Path; return ($p -and ((Get-NormalizedPath $p) -ieq $targetExe)) } catch { return $false }
        })
        foreach ($proc in $locked) {
            Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
        }
        if ($locked.Count -gt 0) { Start-Sleep -Milliseconds 500 }
    }
    Copy-Item -LiteralPath $sourceExe -Destination $targetExe -Force
    try { Unblock-File -LiteralPath $targetExe -ErrorAction SilentlyContinue } catch { }
    $exeCopied = $true
    Write-Host "EXE installed: $targetExe"
}

$pluginsCopied = 0
$pluginsBackedUp = 0
$pluginsSkipped = 0
$pluginDir = Join-Path $DataDir 'expansions'
if (-not $NoPlugins) {
    $sourcePlugins = @(Get-ChildItem -LiteralPath $DistDir -Filter '*.dll' -File | Sort-Object Name)
    if ($sourcePlugins.Count -gt 0) {
        New-Item -ItemType Directory -Force -Path $pluginDir | Out-Null
        foreach ($plugin in $sourcePlugins) {
            $dest = Join-Path $pluginDir $plugin.Name
            if (Test-SameFileContent $plugin.FullName $dest) {
                $pluginsSkipped++
                continue
            }
            if (Test-Path -LiteralPath $dest -PathType Leaf) {
                $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
                $backup = $dest + '.backup-' + $stamp
                Copy-Item -LiteralPath $dest -Destination $backup -Force
                $pluginsBackedUp++
                Write-Host "Backed up existing plugin: $backup"
            }
            try {
                Copy-Item -LiteralPath $plugin.FullName -Destination $dest -Force
            } catch {
                throw "Could not update $dest. Exit DesktopTurntable from the tray and run the installer again. $($_.Exception.Message)"
            }
            try { Unblock-File -LiteralPath $dest -ErrorAction SilentlyContinue } catch { }
            $pluginsCopied++
        }
        Write-Host ("Plugins installed under {0}: copied={1}, unchanged={2}, backups={3}" -f $pluginDir, $pluginsCopied, $pluginsSkipped, $pluginsBackedUp)
    }
}

$shortcutPath = ''
if (-not $NoShortcut) {
    $desktop = [System.Environment]::GetFolderPath([System.Environment+SpecialFolder]::DesktopDirectory)
    if ([string]::IsNullOrEmpty($desktop)) { throw 'Could not locate the current user desktop folder.' }
    $shortcutPath = Join-Path $desktop 'DesktopTurntable.lnk'
    $shell = New-Object -ComObject WScript.Shell
    try {
        $shortcut = $shell.CreateShortcut($shortcutPath)
        $shortcut.TargetPath = $targetExe
        $shortcut.WorkingDirectory = $InstallDir
        $shortcut.IconLocation = ($targetExe + ',0')
        $shortcut.Description = 'DesktopTurntable'
        $shortcut.Save()
    } finally {
        [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($shell)
    }
    Write-Host "Shortcut created: $shortcutPath"
}

$launched = $false
$runningPid = ''
if (-not $NoLaunch) {
    $already = @(Get-Process -Name 'DesktopTurntable' -ErrorAction SilentlyContinue)
    if ($already.Count -gt 0) {
        Write-Host ("DesktopTurntable is already running (PID {0}); skipping launch." -f $already[0].Id)
    } else {
        Start-Process -FilePath $targetExe -WorkingDirectory $InstallDir
        $process = $null
        for ($i = 0; $i -lt 24 -and $null -eq $process; $i++) {
            Start-Sleep -Milliseconds 250
            $process = Get-Process -Name 'DesktopTurntable' -ErrorAction SilentlyContinue | Select-Object -First 1
        }
        if ($null -eq $process) {
            throw "The application was installed but did not stay running. Check %LOCALAPPDATA%\DesktopTurntable\log.txt."
        }
        $launched = $true
        $runningPid = [string]$process.Id
        Write-Host ("DesktopTurntable started (PID {0})." -f $runningPid)
    }
}

Write-Host ''
Write-Host 'DesktopTurntable install summary'
Write-Host ("  install_dir={0}" -f $InstallDir)
Write-Host ("  exe={0}" -f $targetExe)
Write-Host ("  exe_updated={0}" -f $exeCopied)
if (-not $NoPlugins) {
    Write-Host ("  plugin_dir={0}" -f $pluginDir)
    Write-Host ("  plugins_copied={0}; plugins_unchanged={1}; backups={2}" -f $pluginsCopied, $pluginsSkipped, $pluginsBackedUp)
}
Write-Host ("  shortcut={0}" -f $shortcutPath)
Write-Host ("  launched={0}; pid={1}" -f $launched, $runningPid)
Write-Host 'Open the tray menu (or double-click the tray icon) to open the control panel.'
