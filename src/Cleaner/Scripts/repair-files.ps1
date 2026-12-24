$restart = $false
'::5 Checking the drive (1 of 3)'
chkdsk.exe $env:SystemDrive /scan
if ($LASTEXITCODE -ge 3) { throw 'Windows found drive errors it cannot fix while running. Restart, then run "chkdsk C: /f" from a terminal.' }
'::25 Repairing the Windows image (2 of 3). This can take 20 minutes'
dism.exe /English /Online /Cleanup-Image /RestoreHealth
if ($LASTEXITCODE -eq 3010) { $restart = $true } elseif ($LASTEXITCODE -ne 0) { throw "DISM stopped with code $LASTEXITCODE. Check your internet connection and try again." }
'::65 Checking system files (3 of 3)'
sfc.exe /scannow
if ($LASTEXITCODE -ne 0) { throw 'Some system files could not be repaired. Restart and run this again.' }
if ($restart) { 'Restart Windows to finish the repair.' }
