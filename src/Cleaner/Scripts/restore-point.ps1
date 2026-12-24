$ErrorActionPreference = 'Stop'
$key = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore'
Enable-ComputerRestore -Drive "$env:SystemDrive\"
# Windows allows one restore point a day unless this is 0. It goes back afterwards.
$before = (Get-ItemProperty $key).SystemRestorePointCreationFrequency
Set-ItemProperty $key SystemRestorePointCreationFrequency 0 -Type DWord
try { Checkpoint-Computer -Description 'Before Duskbar' -RestorePointType MODIFY_SETTINGS -WarningAction Stop }
finally {
  if ($null -eq $before) { Remove-ItemProperty $key SystemRestorePointCreationFrequency } else { Set-ItemProperty $key SystemRestorePointCreationFrequency $before -Type DWord }
}
