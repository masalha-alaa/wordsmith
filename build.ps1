[CmdletBinding()]
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (!(Test-Path "$framework\csc.exe")) {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}
$output = Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Force $output | Out-Null
$references = @('System.dll', 'System.Core.dll', 'System.Xml.dll', 'System.Drawing.dll',
    'System.Windows.Forms.dll', 'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll',
    'WPF\PresentationFramework.dll', 'System.Xaml.dll')
$arguments = @('/nologo', '/optimize+', '/platform:anycpu', '/utf8output', '/warnaserror+')
$arguments += $references | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
$sources = @(Get-ChildItem "$PSScriptRoot\src\*.cs" | ForEach-Object { $_.FullName })
$icon = Join-Path $PSScriptRoot 'assets\Wordsmith.ico'
$manifest = Join-Path $PSScriptRoot 'src\app.manifest'
$fontBundle = Join-Path $output 'fonts.resources'
$writer = [System.Resources.ResourceWriter]::new($fontBundle)
try {
    foreach ($name in 'AtkinsonHyperlegibleNext-Regular.ttf', 'AtkinsonHyperlegibleNext-SemiBold.ttf', 'OFL.txt') {
        $stream = [IO.File]::OpenRead((Join-Path "$PSScriptRoot\assets\fonts" $name))
        $writer.AddResource('assets/fonts/' + $name.ToLowerInvariant(), $stream, $true)
    }
} finally { $writer.Dispose() }
& "$framework\csc.exe" @arguments /target:winexe "/win32icon:$icon" "/resource:$icon,Wordsmith.ico" "/resource:$fontBundle,Wordsmith.g.resources" "/win32manifest:$manifest" "/out:$output\Wordsmith.exe" @sources
if ($LASTEXITCODE -ne 0) { throw 'Wordsmith compilation failed.' }
Write-Output "Built $output\Wordsmith.exe"
if ($Test) {
    & "$framework\csc.exe" @arguments /target:exe /main:Wordsmith.Checks "/resource:$icon,Wordsmith.ico" "/resource:$fontBundle,Wordsmith.Checks.g.resources" "/win32manifest:$manifest" "/out:$output\Wordsmith.Checks.exe" @sources "$PSScriptRoot\tests\Checks.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
    & "$output\Wordsmith.Checks.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Verification failed.' }
}
