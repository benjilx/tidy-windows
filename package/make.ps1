# Makes the Microsoft Store package from a published Tidy.exe. Windows only: it needs the Windows SDK.
#   package/make.ps1 -App app -Out out          the package for the Store, which signs it
#   ... -Arch arm64                             for Arm PCs (x64 is the default, x86 is for 32-bit PCs). The Store takes all three at once
#   package/make.ps1 -App app -Out out -Try     signs a copy with a throwaway certificate, installs it, and opens it (test PCs only)
#   ... -Try -Certify                           and runs the checks Microsoft runs before it lets an app in (a few minutes)
param([string]$App, [string]$Out, [ValidateSet('x64', 'arm64', 'x86')][string]$Arch = 'x64', [switch]$Try, [switch]$Certify)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
# the tools that run on this PC, whichever kind of PC the package is for
$mine = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64', 'x64', 'x86' } else { 'x64', 'x86' }
$kit = $mine | ForEach-Object { Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\$_" -ErrorAction SilentlyContinue | Where-Object { Test-Path "$_\makeappx.exe" } | Sort-Object { [version]$_.Parent.Name } | Select-Object -Last 1 } | Select-Object -First 1
if (-not $kit) { throw 'The Windows SDK is not on this PC' }

$box = Join-Path ([IO.Path]::GetTempPath()) "tidy-package-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory $box, $Out -Force | Out-Null
Copy-Item "$App/Tidy.exe" $box
Copy-Item "$PSScriptRoot/Assets" $box -Recurse
$version = [version](Get-Item "$App/Tidy.exe").VersionInfo.FileVersion
if ($version.Major -lt 1) { throw "The Store won't take version $version. It has to start with 1 or more" }
$text = (Get-Content "$PSScriptRoot/AppxManifest.xml" -Raw).Replace('Version="0.0.0.0"', "Version=""$($version.Major).$($version.Minor).$([Math]::Max(0, $version.Build)).0""").Replace('ProcessorArchitecture="x64"', "ProcessorArchitecture=""$Arch""")
Set-Content "$box/AppxManifest.xml" $text -Encoding utf8

# lets Windows pick the sharpest icon for each screen
& "$kit\makepri.exe" createconfig /cf "$box/priconfig.xml" /dq en-US /o | Out-Null
& "$kit\makepri.exe" new /pr $box /cf "$box/priconfig.xml" /of "$box/resources.pri" /o | Out-Null
Remove-Item "$box/priconfig.xml"

$package = Join-Path (Resolve-Path $Out) "Tidy-$Arch.msix"
& "$kit\makeappx.exe" pack /d $box /p $package /o | Select-Object -Last 1
"Made $package, $([math]::Round((Get-Item $package).Length / 1MB)) MB"
if (-not $Try) { return }

$signed = Join-Path (Resolve-Path $Out) "Tidy-$Arch-try.msix"
Copy-Item $package $signed
$id = ([xml]$text).Package.Identity
$cert = New-SelfSignedCertificate -Type Custom -Subject $id.Publisher -KeyUsage DigitalSignature -CertStoreLocation Cert:\CurrentUser\My -TextExtension '2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}'
Export-Certificate -Cert $cert -FilePath "$box/try.cer" | Out-Null
Import-Certificate -FilePath "$box/try.cer" -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
& "$kit\signtool.exe" sign /fd SHA256 /sha1 $cert.Thumbprint $signed | Out-Null
if ($Certify) {
  # it puts the app on by itself, and takes it off again
  $report = Join-Path (Resolve-Path $Out) 'certification.xml'
  $check = "${env:ProgramFiles(x86)}\Windows Kits\10\App Certification Kit\appcert.exe"
  $PSNativeCommandUseErrorActionPreference = $false
  & $check reset | Out-Null
  & $check test -appxpackagepath $signed -reportoutputpath $report | Out-Null
  $PSNativeCommandUseErrorActionPreference = $true
  if (-not (Test-Path $report)) { throw 'The certification kit never wrote its report' }
  $r = [xml](Get-Content $report -Raw)
  "Microsoft's checks: $($r.REPORT.OVERALL_RESULT)"
  foreach ($t in $r.SelectNodes('//TEST')) {
    $result = $t.SelectSingleNode('RESULT').InnerText.Trim()
    if ($result -eq 'PASS') { "  ok   $($t.NAME)" } else { "  $result $($t.NAME): $(($t.SelectNodes('MESSAGES/MESSAGE') | ForEach-Object { $_.TEXT }) -join ' | ')" }
  }
}
Add-AppxPackage $signed
Remove-Item $signed
$it = Get-AppxPackage $id.Name
"Installed $($it.PackageFullName)"
Start-Process "shell:AppsFolder\$($it.PackageFamilyName)!Tidy"
