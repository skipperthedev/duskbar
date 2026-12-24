# Back to Balanced, then remove only the plans Duskbar added.
powercfg.exe /setactive 381b4222-f694-41f0-9685-ff5bb260df2e
if ($LASTEXITCODE -ne 0) { throw 'The Balanced plan could not be switched on.' }
powercfg.exe /list | Where-Object { $_ -match '\((Defog|WinDock|Duskbar)\)' } | ForEach-Object { powercfg.exe /delete ([regex]::Match($_, '[A-Fa-f0-9-]{36}').Value) }
