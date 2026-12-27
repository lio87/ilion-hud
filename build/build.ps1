#requires -Version 5.1
<#
  Builds the ILION HUD package: publishes the full-trust host, builds the UWP widget,
  packs the MSIX and (optionally) signs it with a self-signed certificate.

  Needs: Visual Studio 2022 with the Universal Windows Platform workload,
  the Windows 11 SDK (10.0.22621) and the .NET 10 SDK.
#>
[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [switch]$Sign,
    [string]$PfxPath = "$PSScriptRoot\ilionhud.pfx",
    [string]$PfxPassword = "ilionhud"
)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$hostProject = Join-Path $root "src\IlionHud.Host\IlionHud.Host.csproj"
$widgetProject = Join-Path $root "src\IlionHud.Widget\IlionHud.Widget.csproj"
$publishDir = Join-Path $root "src\IlionHud.Host\bin\publish"
$packageDir = Join-Path $root "AppPackages"

if (-not (Test-Path (Join-Path $root "third_party\ILION-Setup\Setup.Core\Setup.Core.csproj"))) {
    throw "ILION-Setup submodule missing. Run: git submodule update --init --recursive"
}

Write-Host "== 1/4 publishing the host" -ForegroundColor Cyan
Remove-Item $publishDir -Recurse -Force -ErrorAction SilentlyContinue
& dotnet publish $hostProject -c $Configuration -r win-x64 --self-contained true -p:Platform=x64 -p:Version=0.1.0 -o $publishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

Write-Host "== 2/4 locating MSBuild" -ForegroundColor Cyan
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
if (-not (Test-Path $vswhere)) { throw "vswhere.exe not found. Install Visual Studio 2022." }
$msbuild = & $vswhere -latest -requires Microsoft.Component.MSBuild -find "MSBuild\**\Bin\MSBuild.exe" | Select-Object -First 1
if (-not $msbuild) { throw "MSBuild.exe not found." }
Write-Host "   $msbuild"

Write-Host "== 3/4 building the widget" -ForegroundColor Cyan

# msbuild signs while it packs. Enabling signing without handing it a certificate fails the
# build, so the certificate goes in with the switch that turns signing on.
$signingArgs = @("/p:AppxPackageSigningEnabled=false")
if ($Sign) {
    if (-not (Test-Path $PfxPath)) { throw "Certificate not found: $PfxPath (run build\make-cert.ps1 first)" }
    $signingArgs = @(
        "/p:AppxPackageSigningEnabled=true",
        "/p:PackageCertificateKeyFile=$PfxPath",
        "/p:PackageCertificatePassword=$PfxPassword"
    )
}

& $msbuild $widgetProject /restore /t:Build /p:Configuration=$Configuration /p:Platform=x64 /p:AppxBundle=Never /p:UapAppxPackageBuildMode=SideloadOnly /p:AppxPackageDir="$packageDir\" /p:SolutionDir="$root\" @signingArgs /v:minimal
if ($LASTEXITCODE -ne 0) { throw "widget build failed" }

$msix = Get-ChildItem -Path $packageDir -Recurse -Filter *.msix | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $msix) { throw "No .msix produced under $packageDir" }
Write-Host "   $($msix.FullName)"

Write-Host "== 4/4 checking the package" -ForegroundColor Cyan
if ($Sign) {
    Write-Host "   signed by msbuild with $PfxPath"
} else {
    Write-Host "   unsigned: install it only after signing, or pass -Sign"
}

Write-Host ""
Write-Host "Done. Package: $($msix.FullName)" -ForegroundColor Green
Write-Host "Install it with build\install.cmd, or see docs\BUILD.md for the no-PowerShell route."
