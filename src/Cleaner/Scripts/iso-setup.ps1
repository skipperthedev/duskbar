# Runs once while Windows installs, before the first account exists. Written by Duskbar.
Start-Transcript C:\Windows\Setup\Scripts\Duskbar.log -ErrorAction SilentlyContinue
$junk = #JUNK#
Get-AppxProvisionedPackage -Online | Where-Object { $junk -contains $_.DisplayName } | ForEach-Object { Remove-AppxProvisionedPackage -Online -PackageName $_.PackageName -ErrorAction Continue }

function Put($path, $name, $value) { reg.exe add $path /v $name /t REG_DWORD /d $value /f | Out-Null }
$policy = 'HKLM\SOFTWARE\Policies\Microsoft'
Put "$policy\Windows\CloudContent" DisableWindowsConsumerFeatures 1
Put "$policy\Windows\DataCollection" AllowTelemetry 0
Put "$policy\Windows\WindowsCopilot" TurnOffWindowsCopilot 1
Put "$policy\Windows\WindowsAI" DisableAIDataAnalysis 1
Put "$policy\Dsh" AllowNewsAndInterests 0
Put "$policy\Edge" StartupBoostEnabled 0
Put "$policy\Edge" BackgroundModeEnabled 0
Put "$policy\Edge" HideFirstRunExperience 1
Put 'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\DeliveryOptimization\Config' DODownloadMode 0

# Every new account starts from this one.
reg.exe load HKU\Duskbar C:\Users\Default\NTUSER.DAT | Out-Null
$cdm = 'HKU\Duskbar\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager'
'ContentDeliveryAllowed', 'OemPreInstalledAppsEnabled', 'PreInstalledAppsEnabled', 'SilentInstalledAppsEnabled', 'SoftLandingEnabled', 'SystemPaneSuggestionsEnabled',
'SubscribedContent-338388Enabled', 'SubscribedContent-338389Enabled', 'SubscribedContent-353694Enabled', 'SubscribedContent-353696Enabled' | ForEach-Object { Put $cdm $_ 0 }
Put 'HKU\Duskbar\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo' Enabled 0
Put 'HKU\Duskbar\Software\Microsoft\Windows\CurrentVersion\Privacy' TailoredExperiencesWithDiagnosticDataEnabled 0
Put 'HKU\Duskbar\Software\Microsoft\Windows\CurrentVersion\Search' BingSearchEnabled 0
Put 'HKU\Duskbar\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\TaskbarDeveloperSettings' TaskbarEndTask 1
[gc]::Collect()
reg.exe unload HKU\Duskbar | Out-Null
Stop-Transcript -ErrorAction SilentlyContinue
