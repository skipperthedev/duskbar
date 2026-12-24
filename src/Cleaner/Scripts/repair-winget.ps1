$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
'::10 Getting the WinGet repair tool from Microsoft'
Install-PackageProvider -Name NuGet -MinimumVersion 2.8.5.201 -Force | Out-Null
Install-Module -Name Microsoft.WinGet.Client -Force -Scope AllUsers
'::50 Reinstalling WinGet'
Import-Module Microsoft.WinGet.Client
Repair-WinGetPackageManager -AllUsers
