$ErrorActionPreference = 'Stop'
$key = 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Configuration Manager'
Set-ItemProperty $key EnablePeriodicBackup 1 -Type DWord
Set-ItemProperty $key BackupCount 2 -Type DWord
$action = New-ScheduledTaskAction -Execute 'schtasks.exe' -Argument '/run /i /tn "\Microsoft\Windows\Registry\RegIdleBackup"'
Register-ScheduledTask -Action $action -Trigger (New-ScheduledTaskTrigger -Daily -At 00:30) -TaskName 'AutoRegBackup' -Description 'Backs up the registry' -User 'System' -Force | Out-Null
