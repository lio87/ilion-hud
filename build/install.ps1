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

Write-Host "Installing $MsixPath..."
Add-AppxPackage -Path $MsixPath

Write-Host "Done. Open Xbox Game Bar and look for ILION HUD in the widgets list." -ForegroundColor Green
