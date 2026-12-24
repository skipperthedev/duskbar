$out = powercfg.exe /duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61
$id = [regex]::Match("$out", '[A-Fa-f0-9-]{36}').Value
if (-not $id) { throw 'Windows would not add the Ultimate Performance plan on this PC.' }
powercfg.exe /changename $id 'Ultimate Performance (Duskbar)'
powercfg.exe /setactive $id
if ($LASTEXITCODE -ne 0) { throw 'The power plan could not be switched on.' }
