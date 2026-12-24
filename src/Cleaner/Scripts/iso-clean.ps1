$work = Join-Path $env:ProgramFiles 'Duskbar\installer'
Get-WindowsImage -Mounted | Where-Object { $_.Path -like "$work*" } | ForEach-Object { Dismount-WindowsImage -Path $_.Path -Discard | Out-Null }
if ($env:DUSKBAR_ISO) { Dismount-DiskImage -ImagePath $env:DUSKBAR_ISO -ErrorAction SilentlyContinue | Out-Null }
if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
