#requires -Version 5.1
<#
  Creates the self-signed certificate the package is signed with. The subject must stay
  CN=ILION HUD or it will not match Identity/@Publisher in Package.appxmanifest.
#>
[CmdletBinding()]
param(
    [string]$Subject = "CN=ILION HUD",
    [string]$PfxPath = "$PSScriptRoot\ilionhud.pfx",
    [string]$CerPath = "$PSScriptRoot\ilionhud.cer",
    [string]$PfxPassword = "ilionhud"
)

$ErrorActionPreference = "Stop"

# A certificate that changes every build cannot be used to update an installed copy: Windows checks
# the new package against the certificate it was told to trust on the first install. So when the
# repository holds a stored PFX (two Actions secrets, never a file in the repo), every build is
# signed by the same identity and an update needs no prompt at all.
if ($env:ILION_PFX_B64) {
    if (-not $env:ILION_PFX_PASSWORD) { throw "ILION_PFX_B64 is set but ILION_PFX_PASSWORD is not." }
    [IO.File]::WriteAllBytes($PfxPath, [Convert]::FromBase64String($env:ILION_PFX_B64))
    $secure = ConvertTo-SecureString -String $env:ILION_PFX_PASSWORD -Force -AsPlainText
    $stored = Import-PfxCertificate -FilePath $PfxPath -CertStoreLocation "Cert:\CurrentUser\My" -Password $secure -Exportable
    Export-Certificate -Cert $stored -FilePath $CerPath | Out-Null
    Write-Host "Reusing the stored signing certificate: $($stored.Thumbprint)"
    Write-Host "CER: $CerPath"
    exit 0
}

Write-Host "No stored certificate: making a new one. Updates from this build will need the new certificate trusted once."
$cert = New-SelfSignedCertificate -Type Custom -Subject $Subject -KeyUsage DigitalSignature -FriendlyName "ILION HUD (dev)" -CertStoreLocation "Cert:\CurrentUser\My" -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}")

Export-PfxCertificate -Cert $cert -FilePath $PfxPath -Password (ConvertTo-SecureString -String $PfxPassword -Force -AsPlainText) | Out-Null
Export-Certificate -Cert $cert -FilePath $CerPath | Out-Null

Write-Host "Certificate: $($cert.Thumbprint)"
Write-Host "PFX: $PfxPath"
Write-Host "CER: $CerPath (this is the one the Ally has to trust)"
