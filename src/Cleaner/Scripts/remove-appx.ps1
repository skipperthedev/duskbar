# APP_LIST: one "PackageName|Shown name" per line. Matches names exactly.
$list = @($env:APP_LIST -split "`n" | Where-Object { $_ })
$provisioned = @(Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue)
$failed = @()
for ($i = 0; $i -lt $list.Count; $i++) {
  $id, $name = $list[$i] -split '\|', 2
  "::$([int](100 * $i / $list.Count)) Removing $name"
  try {
    # So it doesn't come back for new accounts or after an update.
    $provisioned | Where-Object DisplayName -EQ $id | ForEach-Object { Remove-AppxProvisionedPackage -Online -PackageName $_.PackageName -ErrorAction Stop | Out-Null }
    Get-AppxPackage -AllUsers -Name $id -ErrorAction SilentlyContinue | ForEach-Object { Remove-AppxPackage -Package $_.PackageFullName -AllUsers -ErrorAction Stop }
  } catch { "$name`: $($_.Exception.Message)"; $failed += $name }
}
if ($failed) { throw "Windows wouldn't remove: $($failed -join ', ')." }
