# Builds CompetitiveDisplay.exe with the C# compiler that comes with Windows (.NET Framework 4.x).
#   .\build.ps1             build and install next to this script
#   .\build.ps1 -NoInstall  build into .\build only
# The app icon comes from assets\icon.png (or .gif/.jpg) if it exists, else a built-in drawing.
param([switch]$NoInstall)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$obj  = Join-Path $root 'build'
$name = 'CompetitiveDisplay'
New-Item -ItemType Directory -Force $obj | Out-Null

# Old copies set aside by an earlier build; any that are still running stay until they exit.
Get-ChildItem $obj -Filter '*.old-*.exe' -ErrorAction SilentlyContinue |
    ForEach-Object { Remove-Item $_.FullName -ErrorAction SilentlyContinue }

$iconSource = Get-ChildItem (Join-Path $root 'assets') -File -ErrorAction SilentlyContinue |
    Where-Object { $_.BaseName -eq 'icon' -and $_.Extension -match '^\.(png|gif|jpe?g|bmp)$' } |
    Select-Object -First 1
& $csc /nologo /codepage:65001 /target:exe /out:"$obj\MakeIcon.exe" /r:System.Drawing.dll "$root\src\MakeIcon.cs"
if ($LASTEXITCODE -ne 0) { throw 'MakeIcon build failed' }
& "$obj\MakeIcon.exe" "$obj\app.ico" "$obj\icon-preview.png" $(if ($iconSource) { $iconSource.FullName } else { '' })
if ($LASTEXITCODE -ne 0) { throw 'icon generation failed' }

$sources = Get-ChildItem "$root\src\*.cs" | Where-Object { $_.Name -ne 'MakeIcon.cs' } | ForEach-Object { $_.FullName }
$built = Join-Path $obj "$name.exe"
# Artwork for the main window: header banner and status stickers (each optional; the app works without them).
$extra = @()
foreach ($art in 'banner.jpg', 'sticker-ok.png', 'sticker-error.png') {
    $file = Join-Path $root "assets\$art"
    if (Test-Path $file) { $extra += "/resource:$file,GameDisplaySwitcher.$art" }
}
& $csc /nologo /codepage:65001 /target:winexe /optimize+ /platform:anycpu `
    "/out:$built" "/win32icon:$obj\app.ico" "/resource:$obj\app.ico,GameDisplaySwitcher.app.ico" @extra `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    $sources
if ($LASTEXITCODE -ne 0) { throw 'build failed' }
if ($NoInstall) { Write-Host "Built $built"; return }

# Install next to this script. If the program is running, Windows still lets us rename its .exe,
# so move the running copy aside; it keeps working until it is closed, and the next start uses the new one.
function Set-Aside($path) {
    $aside = Join-Path $obj ([IO.Path]::GetFileNameWithoutExtension($path) + '.old-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.exe')
    Move-Item $path $aside -ErrorAction Stop
    Write-Host "Moved $([IO.Path]::GetFileName($path)) to $aside (if it is running, it keeps running until you quit it)."
}
$target = Join-Path $root "$name.exe"
try { Copy-Item $built $target -Force -ErrorAction Stop }
catch { Set-Aside $target; Copy-Item $built $target -Force -ErrorAction Stop }

# The program was called GameDisplaySwitcher.exe before 1.3.0; don't leave the old one lying around.
$legacy = Join-Path $root 'GameDisplaySwitcher.exe'
if (Test-Path $legacy) { Set-Aside $legacy }
Write-Host "Built $target"
