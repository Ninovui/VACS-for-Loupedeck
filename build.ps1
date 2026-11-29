# Builds the plugin and packs it as Vacs_<version>.lplug4. Requires the .NET 10 SDK.
$ErrorActionPreference = 'Stop'

$dotnet = "$env:USERPROFILE\.dotnet10\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }

& $dotnet build "$PSScriptRoot\src" -c Release
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

$out = "$PSScriptRoot\bin\Release"
$version = (Select-String -Path "$out\metadata\LoupedeckPackage.yaml" -Pattern '^version:\s*(\S+)').Matches[0].Groups[1].Value
$package = "$PSScriptRoot\Vacs_$version.lplug4"
if (Test-Path $package) { Remove-Item $package }

# Entry names are set by hand because Windows PowerShell would store backslashes in the zip.
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::Open($package, 'Create')
Get-ChildItem "$out\metadata", "$out\win" -File | ForEach-Object {
    $entry = "$($_.Directory.Name)/$($_.Name)"
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $_.FullName, $entry)
}
$zip.Dispose()

Write-Host "Package: $package"
