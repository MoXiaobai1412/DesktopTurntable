#requires -version 5.1
[CmdletBinding()]
param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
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

$refs = @("System.dll", "System.Core.dll", "System.Drawing.dll", "System.Windows.Forms.dll", "System.Xml.dll")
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
$cscArgs += $sources

Write-Host ("Compiler: " + $csc)
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    Write-Error ("Build failed with exit code " + $LASTEXITCODE)
    exit $LASTEXITCODE
}
$fi = Get-Item $out
Write-Host ("Built: " + $fi.FullName)
Write-Host ("Size: {0:N0} bytes ({1:N1} KB)" -f $fi.Length, ($fi.Length / 1KB))
