#requires -version 5.1
[CmdletBinding()]
param([string]$Configuration = "Release")

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
Set-Location $root

$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe" }
if (-not (Test-Path $csc)) { throw "csc.exe from .NET Framework 4.x was not found; cannot build." }

$refs = @("System.dll", "System.Core.dll", "System.Drawing.dll", "System.Windows.Forms.dll", "System.Xml.dll", "System.Web.Extensions.dll")
$wpfDir = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF"
foreach ($name in @("UIAutomationClient.dll", "UIAutomationTypes.dll", "WindowsBase.dll")) { $refs += "$wpfDir\$name" }

# Keep compiler arguments ASCII-relative so Windows PowerShell works from non-ASCII project paths.
$srcDir = "$root\src"
$distDir = "$root\dist"
$pluginDir = "$root\marketplace\expansions"
New-Item -ItemType Directory -Force -Path $distDir, $pluginDir | Out-Null
$hostOut = "$distDir\DesktopTurntable.exe"
$settingsOut = "$pluginDir\SettingsResidentPlugin.dll"
$clipboardOut = "$pluginDir\ClipboardResidentPlugin.dll"
$cleanupOut = "$pluginDir\QuickCleanupResidentPlugin.dll"

$hostOptions = @("/nologo", "/target:winexe", "/platform:anycpu", "/optimize+", "/debug-", "/codepage:65001",
    "/win32icon:assets\app.ico", "/win32manifest:src\app.manifest", "/out:dist\DesktopTurntable.exe",
    "/resource:assets\github.svg,DesktopTurntable.GitHub.svg")
foreach ($r in $refs) { $hostOptions += "/reference:$r" }

function Invoke-Csc([string]$label, [string[]]$arguments) {
    & $csc @arguments
    if ($LASTEXITCODE -ne 0) { throw "$label failed with exit code $LASTEXITCODE" }
    Write-Host "$label OK"
}

Write-Host "Compiler: $csc"
# Pass 1 builds only the public host API needed by external resident plugins.
Invoke-Csc "Host API" ($hostOptions + @("src\*.cs"))
Invoke-Csc "Settings plugin" @("/nologo", "/target:library", "/platform:anycpu", "/optimize+", "/debug-", "/codepage:65001", "/out:marketplace\expansions\SettingsResidentPlugin.dll", "/reference:dist\DesktopTurntable.exe", "/reference:System.dll", "examples\expansions\SettingsResidentPlugin.cs")
Invoke-Csc "Clipboard plugin" @("/nologo", "/target:library", "/platform:anycpu", "/optimize+", "/debug-", "/codepage:65001", "/out:marketplace\expansions\ClipboardResidentPlugin.dll", "/reference:dist\DesktopTurntable.exe", "/reference:System.dll,System.Drawing.dll,System.Windows.Forms.dll", "examples\expansions\ClipboardResidentPlugin.cs")
Invoke-Csc "Cleanup plugin" @("/nologo", "/target:library", "/platform:anycpu", "/optimize+", "/debug-", "/codepage:65001", "/out:marketplace\expansions\QuickCleanupResidentPlugin.dll", "/reference:dist\DesktopTurntable.exe", "/reference:System.dll,System.Drawing.dll,System.Windows.Forms.dll", "examples\expansions\QuickCleanupResidentPlugin.cs")

$clipboardHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $clipboardOut).Hash.ToLowerInvariant()
$cleanupHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $cleanupOut).Hash.ToLowerInvariant()
$hashSource = @"
namespace DesktopTurntable
{
    internal static class BundledPluginHashes
    {
        public const string ClipboardResidentPlugin = "$clipboardHash";
        public const string QuickCleanupResidentPlugin = "$cleanupHash";
    }
}
"@
[IO.File]::WriteAllText("$srcDir\BundledPluginHashes.Generated.cs", $hashSource, (New-Object Text.UTF8Encoding($false)))

# Pass 2 embeds the freshly compiled external plugins into the host executable.
$finalArgs = @($hostOptions)
$finalArgs += "/resource:marketplace\expansions\SettingsResidentPlugin.dll,DesktopTurntable.Bundled.SettingsResidentPlugin.dll"
$finalArgs += "/resource:marketplace\expansions\ClipboardResidentPlugin.dll,DesktopTurntable.Bundled.ClipboardResidentPlugin.dll"
$finalArgs += "/resource:marketplace\expansions\QuickCleanupResidentPlugin.dll,DesktopTurntable.Bundled.QuickCleanupResidentPlugin.dll"
$finalArgs += "src\*.cs"
Invoke-Csc "Host with bundled plugins" $finalArgs

$fi = Get-Item $hostOut
Write-Host ("Built: {0} ({1:N0} bytes)" -f $fi.FullName, $fi.Length)