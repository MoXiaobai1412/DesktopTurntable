#requires -version 5.1
<#
.SYNOPSIS
Captures the real control-panel pages as PNG frames for the README GIFs.

.DESCRIPTION
Loads the compiled application in-process, opens ControlPanelForm off-screen and
navigates its pages through the same private Navigate method the sidebar uses.
DrawToBitmap captures the window without touching the user's desktop. Run with
Windows PowerShell 5.1 in STA mode (it is the default there).

.EXAMPLE
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tools\RenderPanelFrames.ps1 `
    -Exe dist\DesktopTurntable.exe -OutDir $env:TEMP\dt_gif_work\frames\panel
#>
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$OutDir,
    [string]$ExpansionsDir = '',
    [string]$EffectsDir = '',
    [string]$SpaceFile = '',
    [string]$IconsDir = ''
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$Exe = (Resolve-Path $Exe).Path
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$asm = [Reflection.Assembly]::LoadFrom($Exe)
if ($ExpansionsDir) {
    $expType = $asm.GetType('DesktopTurntable.WheelExpansionRegistry')
    $expType.GetField('DirectoryOverride').SetValue($null, (Resolve-Path $ExpansionsDir).Path)
}
if ($EffectsDir) {
    $fxType = $asm.GetType('DesktopTurntable.BackdropEffectRegistry')
    $fxType.GetField('DirectoryOverride').SetValue($null, (Resolve-Path $EffectsDir).Path)
}
if ($SpaceFile) {
    # SpacePins.OverrideFile keeps the demo pins out of the user's real space.txt.
    $spaceType = $asm.GetType('DesktopTurntable.SpacePins')
    $spaceType.GetField('OverrideFile').SetValue($null, (Resolve-Path $SpaceFile).Path)
}
if ($IconsDir) {
    # Keep screenshots of uploaded SVGs out of the real per-user icon store.
    $iconsType = $asm.GetType('DesktopTurntable.CustomIcons')
    $iconsType.GetProperty('RootOverride').SetValue($null, (Resolve-Path $IconsDir).Path, $null)
}
$type = $asm.GetType('DesktopTurntable.ControlPanelForm')
$flags = [Reflection.BindingFlags]'Instance,NonPublic,Public'
$ctor = $type.GetConstructors($flags)[0]
$form = $ctor.Invoke([object[]]@($null, 'overview'))
$form.StartPosition = 'Manual'
$form.Location = New-Object System.Drawing.Point(40, 40)
$form.Show()
try {
    [System.Windows.Forms.Application]::DoEvents()
    Start-Sleep -Milliseconds 450
    $navigate = $type.GetMethod('Navigate', $flags)
    $pages = @('general', 'space-settings', 'space-pins', 'space-plugins', 'space-store',
        'appearance-settings', 'backdrop-home', 'backdrop-store', 'icons', 'help')
    foreach ($page in $pages) {
        $navigate.Invoke($form, [object[]]@($page)) | Out-Null
        for ($i = 0; $i -lt 16; $i++) {
            [System.Windows.Forms.Application]::DoEvents()
            Start-Sleep -Milliseconds 35
        }
        if ($page -eq 'space-store' -or $page -eq 'backdrop-store') {
            # The store pulls its catalog from GitHub in the background; wait until the rows exist
            # (bounded so the renderer still works offline and simply captures the loading state).
            $storeField = if ($page -eq 'space-store') { '_spaceStorePage' } else { '_backdropStorePage' }
            $store = $type.GetField($storeField, $flags).GetValue($form)
            $loading = $store.GetType().GetField('_loading', $flags)
            for ($i = 0; $i -lt 160; $i++) {
                [System.Windows.Forms.Application]::DoEvents()
                if (-not $loading.GetValue($store)) { break }
                Start-Sleep -Milliseconds 50
            }
            for ($i = 0; $i -lt 10; $i++) {
                [System.Windows.Forms.Application]::DoEvents()
                Start-Sleep -Milliseconds 35
            }
        }
        $bmp = New-Object System.Drawing.Bitmap $form.Width, $form.Height
        $form.DrawToBitmap($bmp, (New-Object System.Drawing.Rectangle 0, 0, $form.Width, $form.Height))
        $path = Join-Path $OutDir ($page + '.png')
        $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        Write-Output ("{0} {1}x{2}" -f $path, $form.Width, $form.Height)
    }
}
finally {
    $form.Close()
    $form.Dispose()
}
