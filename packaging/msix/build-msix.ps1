<#
.SYNOPSIS  Builds the unsigned Microsoft Store package (MSIX) from a self-contained publish folder.
.EXAMPLE   pwsh packaging/msix/build-msix.ps1 -Version 1.2.3 -PublishDir .artifacts/publish -OutDir .artifacts/msix
Partner Center signs the package when it is uploaded, so no certificate is needed here. The identity values come from the
environment (repository variables in CI) and must match the app reserved in Partner Center; the defaults only make the
package structurally valid for CI.
   STORE_IDENTITY_NAME            e.g. 12345KasunRathnayaka.FolioReader
   STORE_PUBLISHER                e.g. CN=ABCDEF01-2345-6789-ABCD-EF0123456789
   STORE_PUBLISHER_DISPLAY_NAME   e.g. Kasun Rathnayaka
#>
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$PublishDir,
    [string]$OutDir = '.artifacts/msix'
)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^(\d+)\.(\d+)\.(\d+)') { throw "Version '$Version' must start with major.minor.patch." }
# Store packages need four numbers and the Store reserves the last one: always .0
$packageVersion = "$($Matches[1]).$($Matches[2]).$($Matches[3]).0"
$identity = if ($env:STORE_IDENTITY_NAME) { $env:STORE_IDENTITY_NAME } else { 'KasunRathnayaka.FolioReader' }
$publisher = if ($env:STORE_PUBLISHER) { $env:STORE_PUBLISHER } else { 'CN=00000000-0000-0000-0000-000000000000' }
$publisherName = if ($env:STORE_PUBLISHER_DISPLAY_NAME) { $env:STORE_PUBLISHER_DISPLAY_NAME } else { 'Kasun Rathnayaka' }

$here = $PSScriptRoot
$stage = Join-Path ([IO.Path]::GetTempPath()) ("folio-msix-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage | Out-Null
try {
    Copy-Item -Path (Join-Path $PublishDir '*') -Destination $stage -Recurse -Exclude '*.pdb'
    Copy-Item -Path (Join-Path $here 'Assets') -Destination (Join-Path $stage 'Assets') -Recurse
    $manifest = (Get-Content (Join-Path $here 'AppxManifest.xml') -Raw).
        Replace('{{IDENTITY_NAME}}', $identity).Replace('{{PUBLISHER}}', $publisher).
        Replace('{{PUBLISHER_DISPLAY_NAME}}', [Security.SecurityElement]::Escape($publisherName)).Replace('{{VERSION}}', $packageVersion)
    Set-Content -Path (Join-Path $stage 'AppxManifest.xml') -Value $manifest -Encoding UTF8

    $makeappx = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\makeappx.exe" -ErrorAction SilentlyContinue |
        Sort-Object { [version]($_.Directory.Parent.Name) } -Descending | Select-Object -First 1
    if (-not $makeappx) { throw 'makeappx.exe was not found. Install the Windows 10/11 SDK.' }
    New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
    $package = Join-Path (Resolve-Path $OutDir) "FolioReader-$packageVersion-x64.msix"
    & $makeappx.FullName pack /d $stage /p $package /o
    if ($LASTEXITCODE -ne 0) { throw "makeappx failed with exit code $LASTEXITCODE." }
    Write-Host "Built $package"
}
finally { Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue }
