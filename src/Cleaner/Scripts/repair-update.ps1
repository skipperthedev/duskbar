# Resets Windows Update only. WinUtil's version also deletes every policy on the PC, including browser and
# DNS filter settings that have nothing to do with updates. This one touches the Windows Update values alone.
'::10 Stopping Windows Update'
Stop-Service BITS, wuauserv, UsoSvc, cryptsvc -Force -ErrorAction SilentlyContinue
'::30 Clearing its downloads'
$stamp = Get-Date -Format 'yyyyMMddHHmmss'
Remove-Item "$env:ProgramData\Microsoft\Network\Downloader\qmgr*.dat" -Force -ErrorAction SilentlyContinue
foreach ($folder in "$env:SystemRoot\SoftwareDistribution", "$env:SystemRoot\System32\catroot2") {
  Get-Item "$folder.duskbar-*" -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
  if (Test-Path -LiteralPath $folder) { Rename-Item -LiteralPath $folder "$(Split-Path $folder -Leaf).duskbar-$stamp" -ErrorAction Continue }
}
'::60 Resetting its settings'
$wu = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate'
'DisableWindowsUpdateAccess', 'ExcludeWUDriversInQualityUpdate' | ForEach-Object { Remove-ItemProperty $wu $_ -ErrorAction SilentlyContinue }
'NoAutoUpdate', 'AUOptions', 'NoAutoRebootWithLoggedOnUsers', 'AUPowerManagement' | ForEach-Object { Remove-ItemProperty "$wu\AU" $_ -ErrorAction SilentlyContinue }
'AccountDomainSid', 'PingID', 'SusClientId' | ForEach-Object { Remove-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate' $_ -ErrorAction SilentlyContinue }
Set-Service BITS -StartupType Manual
Set-Service wuauserv -StartupType Manual
Set-Service UsoSvc -StartupType Automatic
Set-Service cryptsvc -StartupType Automatic
'::80 Starting Windows Update'
Start-Service cryptsvc, BITS, wuauserv, UsoSvc -ErrorAction Stop
Start-Process UsoClient.exe StartScan -WindowStyle Hidden -ErrorAction SilentlyContinue
