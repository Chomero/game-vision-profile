# Builds GameDisplaySwitcher.exe with the C# compiler that comes with Windows (.NET Framework 4.x).
#   .\build.ps1             build and install next to this script
#   .\build.ps1 -NoInstall  build into .\build only
param([switch]$NoInstall)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$obj  = Join-Path $root 'build'
New-Item -ItemType Directory -Force $obj | Out-Null

# Old copies set aside by an earlier build; any that are still running stay until they exit.
Get-ChildItem $obj -Filter 'GameDisplaySwitcher.old-*.exe' -ErrorAction SilentlyContinue |
    ForEach-Object { Remove-Item $_.FullName -ErrorAction SilentlyContinue }

& $csc /nologo /codepage:65001 /target:exe /out:"$obj\MakeIcon.exe" /r:System.Drawing.dll "$root\src\MakeIcon.cs"
if ($LASTEXITCODE -ne 0) { throw 'MakeIcon build failed' }
& "$obj\MakeIcon.exe" "$obj\app.ico" "$obj\icon-preview.png"
if ($LASTEXITCODE -ne 0) { throw 'icon generation failed' }

$sources = Get-ChildItem "$root\src\*.cs" | Where-Object { $_.Name -ne 'MakeIcon.cs' } | ForEach-Object { $_.FullName }
$built = Join-Path $obj 'GameDisplaySwitcher.exe'
& $csc /nologo /codepage:65001 /target:winexe /optimize+ /platform:anycpu `
    "/out:$built" "/win32icon:$obj\app.ico" "/resource:$obj\app.ico,GameDisplaySwitcher.app.ico" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    $sources
if ($LASTEXITCODE -ne 0) { throw 'build failed' }
if ($NoInstall) { Write-Host "Built $built"; return }

# Install next to this script. If the program is running, Windows still lets us rename its .exe,
# so move the running copy aside; it keeps working until it is closed, and the next start uses the new one.
$target = Join-Path $root 'GameDisplaySwitcher.exe'
try { Copy-Item $built $target -Force -ErrorAction Stop }
catch {
    $aside = Join-Path $obj ('GameDisplaySwitcher.old-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.exe')
    Move-Item $target $aside -ErrorAction Stop
    Copy-Item $built $target -Force -ErrorAction Stop
    Write-Host "Program was running: old copy moved to $aside (it keeps running until you quit it)."
}
Write-Host "Built $target"
