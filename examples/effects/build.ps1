param(
    [string]$OutputDir = (Join-Path $env:LOCALAPPDATA 'DesktopTurntable\effects')
)
$ErrorActionPreference = 'Stop'

# Build every example effect in this folder as its own DLL and install it in
# the per-user effects folder. Close DesktopTurntable first if it has already
# loaded an older copy of one of these DLLs.
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent (Split-Path -Parent $here)
$exe = Join-Path $root 'dist\DesktopTurntable.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw "Build the app first: $exe was not found." }
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw 'C# compiler (csc.exe, .NET Framework 4.8) was not found.' }
if (-not (Test-Path -LiteralPath $OutputDir)) { New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null }

$count = 0
foreach ($source in (Get-ChildItem -LiteralPath $here -Filter '*.cs' -File | Sort-Object Name)) {
    $dll = Join-Path $OutputDir ($source.BaseName + '.dll')
    Write-Host ("Compiling {0} -> {1}" -f $source.Name, $dll)
    & $csc /nologo /target:library /optimize+ /codepage:65001 "/reference:$exe" /reference:System.Drawing.dll "/out:$dll" $source.FullName
    if ($LASTEXITCODE -ne 0) { throw "Failed to compile $($source.Name). If the DLL is loaded, exit DesktopTurntable and run this script again." }
    $count++
}
Write-Host "Installed $count example effect(s) to $OutputDir"
Write-Host 'Open DesktopTurntable -> Appearance & Backdrop -> Reload effects, or restart the app.'
