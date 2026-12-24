Set-Service w32time -StartupType Manual
Start-Service w32time -ErrorAction Stop
w32tm.exe /config /update /manualpeerlist:"pool.ntp.org,0x8" /syncfromflags:MANUAL
if ($LASTEXITCODE -ne 0) { throw 'The time server could not be changed.' }
Restart-Service w32time
w32tm.exe /resync
exit 0
