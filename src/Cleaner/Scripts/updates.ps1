# APP_LIST: default, security or off. Adapted from WinUtil.
$ErrorActionPreference = 'Stop'
$wu = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate'; $au = "$wu\AU"
$drivers = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DriverSearching'
$paths = 'InstallService', 'UpdateOrchestrator', 'UpdateAssistant', 'WaaSMedic', 'WindowsUpdate' | ForEach-Object { "\Microsoft\Windows\$_\*" }
function Put($path, $name, $value) { if (-not (Test-Path $path)) { New-Item $path -Force | Out-Null }; Set-ItemProperty $path $name $value -Type DWord }
function Clear-Values($path, $names) { foreach ($n in $names) { Remove-ItemProperty $path $n -ErrorAction SilentlyContinue } }

'::20 Changing Windows Update'
Clear-Values $au 'NoAutoUpdate', 'AUOptions', 'NoAutoRebootWithLoggedOnUsers', 'AUPowerManagement'
Clear-Values $wu 'DisableWindowsUpdateAccess', 'ExcludeWUDriversInQualityUpdate', 'DeferFeatureUpdates', 'DeferFeatureUpdatesPeriodInDays', 'DeferQualityUpdates', 'DeferQualityUpdatesPeriodInDays'
Clear-Values $drivers 'DontPromptForWindowsUpdate', 'DontSearchWindowsUpdate', 'DriverUpdateWizardWuSearchEnabled'

if ($env:APP_LIST -eq 'off') {
  Put $au 'NoAutoUpdate' 1; Put $au 'AUOptions' 1
  foreach ($s in 'wuauserv', 'UsoSvc') { Stop-Service $s -Force -ErrorAction SilentlyContinue; Set-Service $s -StartupType Disabled }
} else {
  Set-Service BITS -StartupType Manual; Set-Service wuauserv -StartupType Manual; Set-Service UsoSvc -StartupType Automatic
  Start-Service UsoSvc -ErrorAction SilentlyContinue
}
if ($env:APP_LIST -eq 'security') {
  Put $wu 'DeferFeatureUpdates' 1; Put $wu 'DeferFeatureUpdatesPeriodInDays' 365
  Put $wu 'DeferQualityUpdates' 1; Put $wu 'DeferQualityUpdatesPeriodInDays' 4
  Put $wu 'ExcludeWUDriversInQualityUpdate' 1; Put $au 'AUOptions' 3; Put $au 'AUPowerManagement' 0
  Put $drivers 'DontPromptForWindowsUpdate' 1; Put $drivers 'DontSearchWindowsUpdate' 1; Put $drivers 'DriverUpdateWizardWuSearchEnabled' 0
}
'::70 Changing its scheduled tasks'
$tasks = $paths | ForEach-Object { Get-ScheduledTask -TaskPath $_ -ErrorAction SilentlyContinue }
if ($env:APP_LIST -eq 'off') { $tasks | Disable-ScheduledTask -ErrorAction SilentlyContinue | Out-Null } else { $tasks | Enable-ScheduledTask -ErrorAction SilentlyContinue | Out-Null }
