#requires -Version 5.1
<#
  Installs ILION HUD on this PC: trusts the certificate, then adds the package.
  Run from an elevated prompt. If PowerShell scripts are blocked by policy, use the
  manual route in docs/BUILD.md instead; it needs no PowerShell at all.
#>
[CmdletBinding()]
param(
    [string]$MsixPath,
    [string]$CerPath = "$PSScriptRoot\ilionhud.cer"
)

$ErrorActionPreference = "Stop"

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Run this from an elevated PowerShell."
}

if (-not (Test-Path $CerPath)) { throw "Certificate not found: $CerPath" }
if (-not $MsixPath) {
    $MsixPath = Get-ChildItem -Path (Join-Path (Split-Path $PSScriptRoot -Parent) "AppPackages") -Recurse -Filter *.msix | Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (-not $MsixPath -or -not (Test-Path $MsixPath)) { throw "No .msix found. Build first: build\build.ps1 -Sign" }

Write-Host "Trusting $CerPath for this machine..."
Import-Certificate -FilePath $CerPath -CertStoreLocation "Cert:\LocalMachine\TrustedPeople" | Out-Null

# The package needs UWP framework packages that a clean Windows may not have. They ship next to
# this script (the build puts them there), so they are installed first, quietly, when present.
$deps = @(Get-ChildItem -Path $PSScriptRoot -Filter *.appx -ErrorAction SilentlyContinue |
          Where-Object { $_.Name -notmatch 'ARM|arm' } | Select-Object -ExpandProperty FullName)
if ($deps.Count -eq 0) {
    $deps = @(Get-ChildItem -Path (Join-Path (Split-Path $PSScriptRoot -Parent) "AppPackages") -Recurse -Filter *.appx -ErrorAction SilentlyContinue |
              Where-Object { $_.FullName -match '\\x64\\' } | Select-Object -ExpandProperty FullName)
}

if ($deps.Count -gt 0) {
    Write-Host "Installing $($deps.Count) framework package(s) the app needs..."
    Add-AppxPackage -Path $MsixPath -DependencyPath $deps
} else {
    Write-Host "Installing $MsixPath..."
    Add-AppxPackage -Path $MsixPath
}

Write-Host "Done. Open Xbox Game Bar and look for ILION HUD in the widgets list." -ForegroundColor Green
