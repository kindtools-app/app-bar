# Builds the Microsoft Store package (MSIX) from an already published AppBar.exe.
# Usage (normally called by ..\publish.ps1):
#   powershell -NoProfile -ExecutionPolicy Bypass -File packaging\build-msix.ps1 -Exe dist\1.0.0\AppBar.exe -Version 1.0.0 -OutDir dist\1.0.0
# The package is unsigned: Partner Center signs Store submissions.
param(
    [Parameter(Mandatory)][string]$Exe,
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$OutDir
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Add-Type -AssemblyName System.Drawing

# --- makeappx.exe from the Microsoft.Windows.SDK.BuildTools NuGet package (no Windows SDK install needed)
dotnet restore (Join-Path $PSScriptRoot 'Packaging.csproj') | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Restoring Microsoft.Windows.SDK.BuildTools failed' }
$nuget = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
$makeappx = Get-ChildItem (Join-Path $nuget 'microsoft.windows.sdk.buildtools') -Recurse -Filter makeappx.exe |
    Where-Object { $_.FullName -match '\\x64\\' } | Sort-Object FullName -Descending | Select-Object -First 1
if (-not $makeappx) { throw 'makeappx.exe not found in the BuildTools package' }

# --- identity (Partner Center -> Product identity)
$identity = Get-Content (Join-Path $PSScriptRoot 'store-identity.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if ($identity.IdentityName -like '*PLACEHOLDER*') {
    Write-Warning 'store-identity.json still has placeholder values: this package is for local tests only, not for the Store.'
}

# --- layout: exe, license, privacy, images, manifest
$layout = Join-Path $OutDir 'msix-layout'
if (Test-Path $layout) { Remove-Item $layout -Recurse -Force }   # temporary folder of this build only
New-Item -ItemType Directory -Force (Join-Path $layout 'Assets') | Out-Null
Copy-Item $Exe (Join-Path $layout 'AppBar.exe')
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $layout 'LICENSE.txt')
Copy-Item (Join-Path $root 'PRIVACY.md') (Join-Path $layout 'PRIVACY.md')

# Logos from the app icon (256 px frame), centred on a transparent background.
# The 256 px frame is stored as PNG inside the .ico, which Icon.ToBitmap cannot read: take the frame's bytes directly.
$ico = [System.IO.File]::ReadAllBytes((Join-Path $root 'src\AppBar.App\appbar.ico'))
$best = 0; $bestSize = 0
for ($i = 0; $i -lt [BitConverter]::ToUInt16($ico, 4); $i++) {
    $e = 6 + 16 * $i; $w = if ($ico[$e] -eq 0) { 256 } else { $ico[$e] }
    if ($w -gt $bestSize) { $bestSize = $w; $best = $e }
}
$frame = New-Object System.IO.MemoryStream ($ico, [BitConverter]::ToInt32($ico, $best + 12), [BitConverter]::ToInt32($ico, $best + 8))
$source = [System.Drawing.Image]::FromStream($frame)
function New-Logo([int]$width, [int]$height, [string]$path, [double]$scale = 1.0) {
    $bmp = New-Object System.Drawing.Bitmap $width, $height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.Clear([System.Drawing.Color]::Transparent)
    $size = [int]([Math]::Min($width, $height) * $scale)
    $g.DrawImage($source, [int](($width - $size) / 2), [int](($height - $size) / 2), $size, $size)
    $g.Dispose()
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}
$assets = Join-Path $layout 'Assets'
New-Logo 50 50 (Join-Path $assets 'StoreLogo.png')
New-Logo 44 44 (Join-Path $assets 'Square44x44Logo.png')
New-Logo 150 150 (Join-Path $assets 'Square150x150Logo.png') 0.7
New-Logo 310 150 (Join-Path $assets 'Wide310x150Logo.png') 0.7
$source.Dispose(); $frame.Dispose()

$manifest = Get-Content (Join-Path $PSScriptRoot 'AppxManifest.template.xml') -Raw -Encoding UTF8
$manifest = $manifest.Replace('{{IdentityName}}', $identity.IdentityName).
    Replace('{{Publisher}}', [System.Security.SecurityElement]::Escape($identity.Publisher)).
    Replace('{{PublisherDisplayName}}', [System.Security.SecurityElement]::Escape($identity.PublisherDisplayName)).
    Replace('{{Version}}', "$Version.0")
[System.IO.File]::WriteAllText((Join-Path $layout 'AppxManifest.xml'), $manifest, (New-Object System.Text.UTF8Encoding $false))

# --- pack
$msix = Join-Path $OutDir "KindtoolsAppBar-$Version.msix"
& $makeappx.FullName pack /o /d $layout /p $msix | Out-Null
if ($LASTEXITCODE -ne 0) { throw "makeappx failed ($LASTEXITCODE)" }
Remove-Item $layout -Recurse -Force
