# Builds the Folio setup program from a `dotnet publish` folder.
#   pwsh installer/build-installer.ps1 -Version 1.2.3 -SourceDir .artifacts/release
# Output: .artifacts/installer/Folio-<version>-setup.exe (unsigned: signing needs a code-signing certificate).
param(
    [Parameter(Mandatory)] [string] $Version,
    [string] $SourceDir = '.artifacts/release'
)
$ErrorActionPreference = 'Stop'
$iscc = (Get-Command iscc.exe -ErrorAction SilentlyContinue).Source
if (-not $iscc) { $iscc = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe' }
if (-not (Test-Path $iscc)) {
    choco install innosetup --no-progress -y | Out-Host
    $iscc = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
}
$source = (Resolve-Path $SourceDir).Path
& $iscc "/DAppVersion=$Version" "/DSourceDir=$source" (Join-Path $PSScriptRoot 'folio.iss')
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with exit code $LASTEXITCODE" }
