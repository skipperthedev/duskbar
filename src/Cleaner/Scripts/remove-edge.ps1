# WinUtil's method: an empty file where old Edge used to be makes the official uninstaller willing to run.
$setup = Resolve-Path "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\*\Installer\setup.exe" -ErrorAction SilentlyContinue | Select-Object -Last 1
if (-not $setup) { throw 'Microsoft Edge is not installed.' }
'::20 Removing Edge'
New-Item "$env:SystemRoot\SystemApps\Microsoft.MicrosoftEdge_8wekyb3d8bbwe\MicrosoftEdge.exe" -Force -ErrorAction Stop | Out-Null
Start-Process $setup.Path '--uninstall --system-level --force-uninstall --delete-profile' -Wait
if (Test-Path "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe") { throw 'Windows kept Edge. This version does not allow removing it.' }
