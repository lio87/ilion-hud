#requires -Version 5.1
$ErrorActionPreference = "Stop"
$package = Get-AppxPackage -Name "IlionHud"
if (-not $package) { Write-Host "ILION HUD is not installed."; return }
Remove-AppxPackage $package.PackageFullName
Write-Host "Removed $($package.PackageFullName)"
Write-Host "The certificate stays trusted. Remove it from Cert:\LocalMachine\TrustedPeople if you want it gone."
