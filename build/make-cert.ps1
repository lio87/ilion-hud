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

$cert = New-SelfSignedCertificate -Type Custom -Subject $Subject -KeyUsage DigitalSignature -FriendlyName "ILION HUD (dev)" -CertStoreLocation "Cert:\CurrentUser\My" -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}")

Export-PfxCertificate -Cert $cert -FilePath $PfxPath -Password (ConvertTo-SecureString -String $PfxPassword -Force -AsPlainText) | Out-Null
Export-Certificate -Cert $cert -FilePath $CerPath | Out-Null

Write-Host "Certificate: $($cert.Thumbprint)"
Write-Host "PFX: $PfxPath"
Write-Host "CER: $CerPath (this is the one the Ally has to trust)"
