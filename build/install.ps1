#requires -Version 5.1
<#
  Installs Xbox Ally X (XAX) on this PC: trusts the certificate, then adds the package and the
  Windows framework pieces it needs.

  Run install.cmd for the one-click route, or run this file directly: it asks Windows for
  permission by itself when it is not already elevated. If PowerShell scripts are blocked by
  policy, docs\BUILD.md has a route with no PowerShell at all.
#>
[CmdletBinding()]
param(
    [string]$MsixPath,
    [string]$CerPath,
    [switch]$NoPause
)

$ErrorActionPreference = "Stop"

# ---------------------------------------------------------------------------------------------
# One permission prompt, whichever way this was started. A script that throws "run me elevated"
# and stops is a wall in front of the person installing, not a help.
# ---------------------------------------------------------------------------------------------
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host "Asking Windows for permission to install Xbox Ally X..."
    try {
        $arguments = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", "`"$PSCommandPath`"", "-NoPause")
        if ($MsixPath) { $arguments += @("-MsixPath", "`"$MsixPath`"") }
        if ($CerPath) { $arguments += @("-CerPath", "`"$CerPath`"") }
        $child = Start-Process -FilePath "powershell.exe" -ArgumentList $arguments -Verb RunAs -PassThru -Wait
        exit $child.ExitCode
    }
    catch {
        Write-Host "Nothing was installed: the permission prompt was cancelled." -ForegroundColor Yellow
        exit 1
    }
}

function Finish([int]$code) {
    if (-not $NoPause) { Read-Host "Press Enter to close" | Out-Null }
    exit $code
}

function Say($text) { Write-Host $text }

# ---------------------------------------------------------------------------------------------
# What to install: the files next to this script, or the ones the build left behind.
# ---------------------------------------------------------------------------------------------
$root = Split-Path $PSScriptRoot -Parent

if (-not $CerPath) {
    $CerPath = Join-Path $PSScriptRoot "ilionhud.cer"
    if (-not (Test-Path $CerPath)) { $CerPath = Join-Path $root "build\ilionhud.cer" }
}
if (-not (Test-Path $CerPath)) {
    Write-Host "The certificate (ilionhud.cer) is not next to this script. Download every file of the release into one folder and run install.cmd there." -ForegroundColor Yellow
    Finish 1
}

if (-not $MsixPath) {
    $MsixPath = Get-ChildItem -Path $PSScriptRoot -Filter *.msix -ErrorAction SilentlyContinue |
                Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (-not $MsixPath) {
    $MsixPath = Get-ChildItem -Path (Join-Path $root "AppPackages") -Recurse -Filter *.msix -ErrorAction SilentlyContinue |
                Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (-not $MsixPath -or -not (Test-Path $MsixPath)) {
    Write-Host "No .msix found. Download every file of the release into one folder, or build first: build\build.ps1 -Sign" -ForegroundColor Yellow
    Finish 1
}

Say "Installing $(Split-Path $MsixPath -Leaf)"

# ---------------------------------------------------------------------------------------------
# 1. Trust the certificate the package is signed with. This is the step that needs permission.
# ---------------------------------------------------------------------------------------------
Say "Trusting $CerPath for this machine..."
Import-Certificate -FilePath $CerPath -CertStoreLocation "Cert:\LocalMachine\TrustedPeople" | Out-Null

# ---------------------------------------------------------------------------------------------
# 2. The framework packages the app needs. Skip any this PC already has at the same or a newer
#    version: reinstalling one that is identical fails with 0x80073D02 while Armoury Crate or
#    Command Center is running, which is exactly what happened on the first Ally attempt.
# ---------------------------------------------------------------------------------------------
$deps = @(Get-ChildItem -Path $PSScriptRoot -Filter *.appx -ErrorAction SilentlyContinue |
          Where-Object { $_.Name -notmatch 'ARM|arm' } | Select-Object -ExpandProperty FullName)
if ($deps.Count -eq 0) {
    $deps = @(Get-ChildItem -Path (Join-Path $root "AppPackages") -Recurse -Filter *.appx -ErrorAction SilentlyContinue |
              Where-Object { $_.FullName -match '\\x64\\' } | Select-Object -ExpandProperty FullName)
}

$needed = New-Object System.Collections.ArrayList
foreach ($dep in $deps) {
    $name = $null
    $version = $null
    try {
        $identity = (Get-AppxPackageManifest -Path $dep).Package.Identity
        $name = $identity.Name
        $version = [version]$identity.Version
    } catch {
        # An unreadable manifest is not a reason to stop: install it and let Windows decide.
    }

    if ($name -and $version) {
        $have = Get-AppxPackage -Name $name -ErrorAction SilentlyContinue |
                Sort-Object Version -Descending | Select-Object -First 1
        if ($have -and ([version]$have.Version -ge $version)) {
            Say "  $name $($have.Version) is already here, skipping"
            continue
        }
    }

    try {
        Add-AppxPackage -Path $dep -ErrorAction Stop
        Say "  installed $(Split-Path $dep -Leaf)"
        [void]$needed.Add($dep)
    }
    catch {
        if ($_.Exception.Message -match '0x80073D02|0x80073D0A|being used|in use') {
            Say "  $(Split-Path $dep -Leaf) is in use by another app (usually Armoury Crate or Command Center)."
            try {
                Add-AppxPackage -Path $dep -ForceApplicationShutdown -ErrorAction Stop
                Say "  installed $(Split-Path $dep -Leaf) after closing it"
                [void]$needed.Add($dep)
            }
            catch {
                Say "  could not update it now. The version already on this PC may be enough, so carrying on."
            }
        }
        else {
            throw
        }
    }
}

# ---------------------------------------------------------------------------------------------
# 3. The package itself. ForceApplicationShutdown is right here: the widget may be open from an
#    older build, and the new one replaces it.
# ---------------------------------------------------------------------------------------------
Say "Installing the app..."
try {
    if ($needed.Count -gt 0) {
        Add-AppxPackage -Path $MsixPath -DependencyPath $needed.ToArray() -ForceApplicationShutdown
    }
    else {
        Add-AppxPackage -Path $MsixPath -ForceApplicationShutdown
    }
}
catch {
    $message = $_.Exception.Message
    Say ""
    Say "Windows would not install the package:" -ForegroundColor Yellow
    Say "  $message" -ForegroundColor Yellow
    if ($message -match '0x80073D02') {
        Say "Something is using the files. Close Armoury Crate, Command Center and Game Bar, then run install.cmd again."
    }
    elseif ($message -match '0x800B0109|0x800B0100|certificate|trust') {
        Say "The certificate is not trusted yet. Run install.cmd again and choose Yes on the permission prompt."
    }
    Finish 1
}

$package = Get-AppxPackage -Name IlionHud
if (-not $package) {
    Say "The package did not register. Run install.cmd again, and send the message above if it fails the same way." -ForegroundColor Yellow
    Finish 1
}

Say ""
Say "Installed Xbox Ally X $($package.Version) at $($package.InstallLocation)" -ForegroundColor Green
Say "Open Game Bar, open the widgets list, and pick Xbox Ally X."
Finish 0
