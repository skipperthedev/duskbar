$ErrorActionPreference = 'Stop'
$iso = $env:DUSKBAR_ISO
$was = (Get-DiskImage -ImagePath $iso).Attached
if (-not $was) { Mount-DiskImage -ImagePath $iso | Out-Null }
try {
  for ($i = 0; $i -lt 60 -and -not ($letter = (Get-DiskImage -ImagePath $iso | Get-Volume).DriveLetter); $i++) { Start-Sleep -Milliseconds 500 }
  $image = "${letter}:\sources\install.wim", "${letter}:\sources\install.esd" | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
  if (-not $image) { throw 'This ISO does not contain Windows Setup.' }
  if ((Get-WindowsImage -ImagePath $image -Index 1).Architecture -ne 9) { throw 'Only the 64-bit Intel and AMD version of Windows 11 works here.' }
  Get-WindowsImage -ImagePath $image | Where-Object ImageName -Like '*Windows 11*' | ForEach-Object { "edition|$($_.ImageIndex)|$($_.ImageName)" }
} finally { if (-not $was) { Dismount-DiskImage -ImagePath $iso | Out-Null } }
