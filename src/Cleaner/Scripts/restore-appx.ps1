# Registers an app again from the copy Windows keeps. Fails when there is none; Duskbar then uses the Microsoft Store.
$paths = @(Get-AppxPackage -AllUsers -Name $env:APP_LIST) + @(Get-AppxProvisionedPackage -Online | Where-Object DisplayName -EQ $env:APP_LIST)
$manifest = $paths | Where-Object InstallLocation | ForEach-Object { Join-Path $_.InstallLocation 'AppxManifest.xml' } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $manifest) { throw 'No copy on this PC.' }
Add-AppxPackage -Register $manifest -DisableDevelopmentMode -ErrorAction Stop
