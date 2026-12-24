# Adapted from WinUtil.
'::10 Removing Copilot'
Get-AppxProvisionedPackage -Online | Where-Object DisplayName -Like '*Copilot*' | ForEach-Object { Remove-AppxProvisionedPackage -Online -PackageName $_.PackageName | Out-Null }
Get-AppxPackage -AllUsers '*Copilot*' | Remove-AppxPackage -AllUsers -ErrorAction Continue
'::50 Turning off AI features'
function Put($path, $name, $value) { if (-not (Test-Path $path)) { New-Item $path -Force | Out-Null }; Set-ItemProperty $path $name $value -Type DWord }
Put 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot' 'TurnOffWindowsCopilot' 1
Put 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsAI' 'DisableAIDataAnalysis' 1
Put 'HKLM:\SOFTWARE\Policies\WindowsNotepad' 'DisableAIFeatures' 1
if (Get-Service WSAIFabricSvc -ErrorAction SilentlyContinue) { Set-Service WSAIFabricSvc -StartupType Disabled }
'::70 Turning off Recall'
$recall = Get-WindowsOptionalFeature -Online -FeatureName Recall -ErrorAction SilentlyContinue
if ($recall -and $recall.State -eq 'Enabled') { Disable-WindowsOptionalFeature -Online -FeatureName Recall -NoRestart -ErrorAction Stop | Out-Null }
