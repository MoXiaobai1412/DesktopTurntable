#requires -version 5.1
[CmdletBinding()]
param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
Set-Location $root

$candidates = @(
    "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe",
    "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
)
$csc = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) {
    Write-Error "csc.exe from .NET Framework 4.x was not found; cannot build."
    exit 1
}

$refs = @("System.dll", "System.Core.dll", "System.Drawing.dll", "System.Windows.Forms.dll", "System.Xml.dll", "System.Web.Extensions.dll")
$wpfDir = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\WPF"
if (-not (Test-Path $wpfDir)) { $wpfDir = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\WPF" }
$extraRefs = @("UIAutomationClient.dll", "UIAutomationTypes.dll", "WindowsBase.dll") | ForEach-Object { Join-Path $wpfDir $_ }
$sources = Get-ChildItem -Path (Join-Path $root "src") -Filter "*.cs" -File | ForEach-Object { $_.FullName }
$outDir = Join-Path $root "dist"
if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir | Out-Null }
$out = Join-Path $outDir "DesktopTurntable.exe"

$cscArgs = @("/nologo", "/target:winexe", "/platform:anycpu", "/optimize+", "/debug-")
$cscArgs += ("/win32icon:" + (Join-Path $root "assets\app.ico"))
$cscArgs += ("/win32manifest:" + (Join-Path $root "src\app.manifest"))
$cscArgs += ("/out:" + $out)
foreach ($r in $refs) { $cscArgs += "/reference:$r" }
foreach ($r in $extraRefs) { $cscArgs += "/reference:$r" }
$cscArgs += ("/resource:" + (Join-Path $root "assets/github.svg") + ",DesktopTurntable.GitHub.svg")
$cscOptions = $cscArgs
$cscArgs = @($cscOptions) + $sources

Write-Host ("Compiler: " + $csc)
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    Write-Error ("Build failed with exit code " + $LASTEXITCODE)
    exit $LASTEXITCODE
}

# 设置常驻插件已从宿主内建功能提取为独立插件。先编译宿主 API，再编译插件，
# 最后把插件 DLL 作为可选的首启迁移资源嵌回宿主。这样新用户、升级用户和
# 仅拿到 exe 的便携用户都能在「插件管理」里看到并管理它。
$pluginOutDir = Join-Path -Path ([string]$root) -ChildPath 'marketplace\expansions'
if (-not (Test-Path $pluginOutDir)) { New-Item -ItemType Directory -Path $pluginOutDir | Out-Null }
$pluginOut = Join-Path $pluginOutDir "SettingsResidentPlugin.dll"
$pluginSource = Join-Path $root "examples\expansions\SettingsResidentPlugin.cs"
if (-not (Test-Path $pluginSource)) {
    Write-Error ("Missing Settings resident plugin source: " + $pluginSource)
    exit 1
}
$pluginArgs = @("/nologo", "/target:library", "/platform:anycpu", "/optimize+", "/debug-", "/codepage:65001", ("/out:" + $pluginOut), ("/reference:" + $out), "/reference:System.dll", $pluginSource)
& $csc @pluginArgs
if ($LASTEXITCODE -ne 0) {
    Write-Error ("Settings resident plugin build failed with exit code " + $LASTEXITCODE)
    exit $LASTEXITCODE
}

$clipboardOut = Join-Path $pluginOutDir "ClipboardResidentPlugin.dll"
$clipboardSource = Join-Path $root "examples/expansions/ClipboardResidentPlugin.cs"
& $csc /nologo /target:library /platform:anycpu /optimize+ /debug- /codepage:65001 "/out:$clipboardOut" "/reference:$out" /reference:System.dll,System.Drawing.dll,System.Windows.Forms.dll $clipboardSource
if ($LASTEXITCODE -ne 0) { throw "Clipboard plugin build failed." }

$cleanupOut = Join-Path $pluginOutDir "QuickCleanupResidentPlugin.dll"
$cleanupSource = Join-Path $root "examples/expansions/QuickCleanupResidentPlugin.cs"
& $csc /nologo /target:library /platform:anycpu /optimize+ /debug- /codepage:65001 "/out:$cleanupOut" "/reference:$out" /reference:System.dll,System.Drawing.dll,System.Windows.Forms.dll $cleanupSource
if ($LASTEXITCODE -ne 0) { throw "Quick cleanup plugin build failed." }

$bundledArgs = @($cscOptions | Where-Object { $_ -notlike "/out:*" })
$bundledArgs += ("/out:" + $out)
$bundledArgs += ("/resource:" + $pluginOut + ",DesktopTurntable.Bundled.SettingsResidentPlugin.dll")
$bundledArgs += ("/resource:" + $clipboardOut + ",DesktopTurntable.Bundled.ClipboardResidentPlugin.dll")
$bundledArgs += ("/resource:" + $cleanupOut + ",DesktopTurntable.Bundled.QuickCleanupResidentPlugin.dll")
$bundledArgs += $sources
Write-Host "Embedding resident plugins..."
& $csc @bundledArgs
if ($LASTEXITCODE -ne 0) {
    Write-Error ("Build with bundled Settings plugin failed with exit code " + $LASTEXITCODE)
    exit $LASTEXITCODE
}

$pluginInfo = Get-Item $pluginOut
Write-Host ("Built resident plugin: " + $pluginInfo.FullName + " (" + $pluginInfo.Length + " bytes)")
$fi = Get-Item $out
Write-Host ("Built: " + $fi.FullName)
Write-Host ("Size: {0:N0} bytes ({1:N1} KB)" -f $fi.Length, ($fi.Length / 1KB))
