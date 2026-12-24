$list = @(Get-Disk | Where-Object { $_.BusType -eq 'USB' -and -not $_.IsBoot -and -not $_.IsSystem -and $_.Size -ge 7GB } | Sort-Object Number | ForEach-Object {
  [pscustomobject]@{
    number = "$($_.Number)"; id = "$($_.UniqueId)|$($_.SerialNumber)|$($_.Size)"; name = "$($_.FriendlyName)".Trim(); gb = '{0:0}' -f ($_.Size / 1GB)
    letters = (@(Get-Partition -DiskNumber $_.Number -ErrorAction SilentlyContinue | Where-Object DriveLetter | ForEach-Object { "$($_.DriveLetter):" }) -join ', ')
  }
})
ConvertTo-Json $list -Compress
