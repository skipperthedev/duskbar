# Runs OneDrive's own uninstaller. Duskbar never touches the OneDrive folder itself, so your files stay.
$setup = "$env:SystemRoot\System32\OneDriveSetup.exe", "$env:SystemRoot\SysWOW64\OneDriveSetup.exe" | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $setup) {
  $setup = Resolve-Path "$env:ProgramFiles\Microsoft OneDrive\*\OneDriveSetup.exe" -ErrorAction SilentlyContinue | Select-Object -Last 1 -ExpandProperty Path
  $all = '/allusers'
}
if (-not $setup) { throw "OneDrive's uninstaller isn't on this PC. Remove OneDrive from Settings > Apps instead." }
'::20 Removing OneDrive'
Get-Process OneDrive, FileCoAuth -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Process $setup "/uninstall $all" -Wait -ErrorAction Stop
