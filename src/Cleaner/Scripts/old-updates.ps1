# Without /ResetBase, so installed updates can still be removed later.
'::10 Clearing out replaced update files. This can take 10 minutes'
dism.exe /English /Online /Cleanup-Image /StartComponentCleanup
if ($LASTEXITCODE -notin 0, 3010) { throw "DISM stopped with code $LASTEXITCODE." }
