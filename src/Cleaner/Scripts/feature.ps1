# APP_LIST: "on" or "off", then the feature names.
$ErrorActionPreference = 'Stop'
$on, $names = $env:APP_LIST -split "`n"
foreach ($n in $names) {
  "::50 $(if ($on -eq 'on') { 'Adding' } else { 'Removing' }) $n"
  if ($on -eq 'on') { Enable-WindowsOptionalFeature -Online -FeatureName $n -All -NoRestart -WarningAction SilentlyContinue | Out-Null }
  else { Disable-WindowsOptionalFeature -Online -FeatureName $n -NoRestart -WarningAction SilentlyContinue | Out-Null }
}
