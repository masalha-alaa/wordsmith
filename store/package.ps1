[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9.-]{3,50}$')][string]$IdentityName,
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$Publisher,
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$PublisherDisplayName,
    [string]$DisplayName = 'Wordsmith',
    [version]$Version
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$sdk = Get-ItemPropertyValue 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots' KitsRoot10
$makeAppx = Get-ChildItem (Join-Path $sdk 'bin\10.*\x64\makeappx.exe') |
    Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1
if (!$makeAppx) { throw 'Install the Windows 10 or 11 SDK with MakeAppx.exe.' }
$windowsMetadata = Join-Path $sdk "UnionMetadata\$($makeAppx.Directory.Parent.Name)\Windows.winmd"
if (!(Test-Path -LiteralPath $windowsMetadata)) { throw 'Install the Windows SDK metadata for the version of MakeAppx.exe in use.' }

$output = Join-Path $repo 'build\store'
$stage = Join-Path $output ([guid]::NewGuid().ToString('N'))
$payload = Join-Path $stage 'payload'
try {
    & (Join-Path $repo 'build.ps1') -OutputDirectory $payload -WindowsMetadata $windowsMetadata
    if (!$Version) { $Version = (Get-Item (Join-Path $payload 'Wordsmith.exe')).VersionInfo.FileVersion }
    if ($Version.Major -lt 1 -or $Version.Revision -ne 0) {
        throw 'Use a four-part Store version, such as 1.0.1.0, with a positive major and zero revision.'
    }
    [xml]$manifest = Get-Content (Join-Path $PSScriptRoot 'AppxManifest.xml') -Raw -Encoding UTF8
    $id = $manifest.Package.Identity
    $id.SetAttribute('Name', $IdentityName)
    $id.SetAttribute('Publisher', $Publisher)
    $id.SetAttribute('Version', $Version.ToString())
    $manifest.Package.Properties.PublisherDisplayName = $PublisherDisplayName
    $manifest.Package.Properties.DisplayName = $DisplayName
    $manifest.Package.Applications.Application.VisualElements.SetAttribute('DisplayName', $DisplayName)
    $manifest.Package.Applications.Application.Extensions.Extension.StartupTask.SetAttribute('DisplayName', $DisplayName)
    $manifest.Save((Join-Path $payload 'AppxManifest.xml'))
    Copy-Item (Join-Path $PSScriptRoot 'Assets') $payload -Recurse
    Copy-Item (Join-Path $repo 'LICENSE') $payload
    $filename = "${IdentityName}_${Version}_x64.msix"
    $package = Join-Path $stage $filename
    & $makeAppx.FullName pack /d $payload /p $package /o
    if ($LASTEXITCODE -ne 0) { throw 'MSIX packaging failed.' }
    Move-Item -LiteralPath $package -Destination (Join-Path $output $filename) -Force
    Write-Output "Created $(Join-Path $output $filename)"
} finally {
    if ((Test-Path -LiteralPath $stage) -and (Split-Path ([IO.Path]::GetFullPath($stage))) -eq $output) {
        Remove-Item -LiteralPath $stage -Recurse -Force
    }
}
