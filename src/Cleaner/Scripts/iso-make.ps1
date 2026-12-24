# Follows WinUtil's ISO steps. Differences: Windows Update is left alone, an .esd becomes a .wim so it fits on USB
# drives, and the USB drive is checked again right before it is erased.
$ErrorActionPreference = 'Stop'
$iso = $env:DUSKBAR_ISO; $index = [int]$env:DUSKBAR_INDEX
$work = Join-Path $env:ProgramFiles 'Duskbar\installer'; $files = "$work\files"

function Get-Usb {
  $d = Get-Disk -Number ([int]$env:DUSKBAR_DISK)
  if ("$($d.UniqueId)|$($d.SerialNumber)|$($d.Size)" -ne $env:DUSKBAR_DISK_ID) { throw 'The USB drive changed. Choose it again.' }
  if ($d.BusType -ne 'USB' -or $d.IsBoot -or $d.IsSystem) { throw 'That drive is not a USB drive that can be erased.' }
  $d
}
function Copy-All($from, $to, $more) {
  robocopy.exe $from $to /E /R:2 /W:2 /NFL /NDL /NJH /NJS /NP @more
  if ($LASTEXITCODE -ge 8) { throw "Copying files failed (robocopy code $LASTEXITCODE)." }
}

if ($env:DUSKBAR_DISK) { Get-Usb | Out-Null }
if ((Get-PSDrive $env:SystemDrive[0]).Free -lt 16GB) { throw 'There is less than 16 GB free on the Windows drive.' }
if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
New-Item $files -ItemType Directory -Force | Out-Null

'::3 Copying the ISO'
if (-not (Get-DiskImage -ImagePath $iso).Attached) { Mount-DiskImage -ImagePath $iso | Out-Null }
for ($i = 0; $i -lt 60 -and -not ($letter = (Get-DiskImage -ImagePath $iso | Get-Volume).DriveLetter); $i++) { Start-Sleep -Milliseconds 500 }
if (-not $letter) { throw 'The ISO could not be opened.' }
Copy-All "${letter}:\" $files
Dismount-DiskImage -ImagePath $iso | Out-Null
attrib.exe -R "$files\*" /S /D

$wim = "$files\sources\install.wim"
if (-not (Test-Path -LiteralPath $wim)) {
  '::30 Unpacking the Windows image'
  Export-WindowsImage -SourceImagePath "$files\sources\install.esd" -SourceIndex $index -DestinationImagePath $wim -CompressionType Max -CheckIntegrity | Out-Null
  Remove-Item -LiteralPath "$files\sources\install.esd" -Force
  $index = 1
}
$image = Get-WindowsImage -ImagePath $wim -Index $index
if ($image.Architecture -ne 9) { throw 'Only the 64-bit Intel and AMD version of Windows 11 works here.' }

if ($env:DUSKBAR_DRIVERS -eq '1') {
  '::40 Collecting this PC''s drivers'
  $drivers = "$work\drivers"; $storage = "$work\storage"; $mount = "$work\mount"
  New-Item $drivers, $storage, $mount -ItemType Directory -Force | Out-Null
  Export-WindowsDriver -Online -Destination $drivers | Out-Null
  # Setup itself only needs the drivers that let it see the drive.
  Get-ChildItem $drivers -Recurse -Filter *.inf | Where-Object { (Get-Content -LiteralPath $_.FullName -Raw) -match '(?im)^\s*Class\s*=\s*(SCSIAdapter|HDC)\b' } |
    ForEach-Object { Copy-Item -LiteralPath $_.DirectoryName $storage -Recurse -Force }
  $jobs = @(, @($wim, $index, $drivers))
  if (Get-ChildItem $storage) { $jobs += , @("$files\sources\boot.wim", 2, $storage) }
  foreach ($job in $jobs) {
    "::50 Adding drivers to $(Split-Path $job[0] -Leaf)"
    Mount-WindowsImage -ImagePath $job[0] -Index $job[1] -Path $mount | Out-Null
    # One driver that doesn't fit shouldn't cost you the others.
    try { Add-WindowsDriver -Path $mount -Driver $job[2] -Recurse -ErrorAction Continue 2>&1 | Where-Object { $_ -is [Management.Automation.ErrorRecord] } | ForEach-Object { "$_" } }
    catch { Dismount-WindowsImage -Path $mount -Discard | Out-Null; throw }
    Dismount-WindowsImage -Path $mount -Save | Out-Null
  }
}

'::65 Adding your choices'
Remove-Item -LiteralPath "$files\sources\PID.txt" -Force -ErrorAction SilentlyContinue
Set-Content -LiteralPath "$files\sources\ei.cfg" "[EditionID]`r`n$($image.EditionId)`r`n[Channel]`r`nRetail`r`n[VL]`r`n0" -Encoding ASCII
$scripts = "$files\sources\`$OEM`$\`$`$\Setup\Scripts"
New-Item $scripts -ItemType Directory -Force | Out-Null
[IO.File]::WriteAllText("$scripts\Duskbar.ps1", $env:DUSKBAR_SETUP, [Text.UTF8Encoding]::new($true))

$component = 'processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS"'
$xml = @"
<?xml version="1.0" encoding="utf-8"?>
<unattend xmlns="urn:schemas-microsoft-com:unattend" xmlns:wcm="http://schemas.microsoft.com/WMIConfig/2002/State">
<settings pass="windowsPE"><component name="Microsoft-Windows-Setup" $component>
<UseConfigurationSet>true</UseConfigurationSet>
<ImageInstall><OSImage><InstallFrom><MetaData wcm:action="add"><Key>/IMAGE/INDEX</Key><Value>$index</Value></MetaData></InstallFrom></OSImage></ImageInstall>
</component></settings>
<settings pass="specialize"><component name="Microsoft-Windows-Deployment" $component><RunSynchronous>
<RunSynchronousCommand wcm:action="add"><Order>1</Order><Path>powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\Windows\Setup\Scripts\Duskbar.ps1</Path></RunSynchronousCommand>
</RunSynchronous></component></settings>
</unattend>
"@
[void][xml]$xml   # stops here if it isn't valid
[IO.File]::WriteAllText("$files\autounattend.xml", $xml, [Text.UTF8Encoding]::new($false))

if ($env:DUSKBAR_DISK) {
  '::70 Erasing the USB drive'
  $size = (Get-ChildItem -LiteralPath $files -Recurse -File -Force | Measure-Object Length -Sum).Sum
  $disk = Get-Usb
  $room = [Math]::Min($disk.Size - 16MB, 32GB)   # Windows formats FAT32 up to 32 GB
  if ($size -gt $room - 200MB) { throw "The USB drive is too small. It needs $([Math]::Ceiling($size / 1GB) + 1) GB." }
  if ($disk.PartitionStyle -ne 'RAW') { $disk | Clear-Disk -RemoveData -RemoveOEM -Confirm:$false }
  Start-Sleep 2; Update-Disk -Number $disk.Number
  if ((Get-Usb).PartitionStyle -eq 'RAW') { Initialize-Disk -Number $disk.Number -PartitionStyle GPT }
  # The letter comes last, so Explorer doesn't pop up asking to format it.
  $part = if ($disk.Size -gt 32GB) { New-Partition -DiskNumber $disk.Number -Size 32GB } else { New-Partition -DiskNumber $disk.Number -UseMaximumSize }
  $part | Format-Volume -FileSystem FAT32 -NewFileSystemLabel 'WINDOWS11' -Force -Confirm:$false | Out-Null
  $part | Add-PartitionAccessPath -AssignDriveLetter
  Start-Sleep 2
  $usb = (Get-Partition -DiskNumber $disk.Number -PartitionNumber $part.PartitionNumber).DriveLetter
  if (-not $usb) { throw 'Windows gave the USB drive no letter. Unplug it, plug it in and try again.' }
  $skip = @()
  if ((Get-Item -LiteralPath $wim).Length -gt 3800MB) {
    '::75 Splitting the Windows image'   # FAT32 can't hold files over 4 GB; Setup reads the parts itself
    New-Item "${usb}:\sources" -ItemType Directory -Force | Out-Null
    Split-WindowsImage -ImagePath $wim -SplitImagePath "${usb}:\sources\install.swm" -FileSize 3800 -CheckIntegrity | Out-Null
    $skip = '/XF', $wim
  }
  '::85 Copying to the USB drive'
  Copy-All $files "${usb}:\" $skip
} else {
  '::75 Writing the ISO'
  $tool = "${env:ProgramFiles(x86)}\Windows Kits", "$env:ProgramFiles\WinGet\Packages", "$env:LOCALAPPDATA\Microsoft\WinGet\Packages" |
    Where-Object { Test-Path -LiteralPath $_ } | ForEach-Object { Get-ChildItem -LiteralPath $_ -Recurse -Filter oscdimg.exe -ErrorAction SilentlyContinue } |
    Where-Object { $s = Get-AuthenticodeSignature -LiteralPath $_.FullName; $s.Status -eq 'Valid' -and $s.SignerCertificate.Subject -like '*Microsoft Corporation*' } | Select-Object -First 1
  if (-not $tool) { throw "Microsoft's ISO tool (oscdimg) was not found." }
  Copy-Item -LiteralPath "$files\boot\etfsboot.com", "$files\efi\microsoft\boot\efisys.bin" $work
  # The path has a space in it, which -bootdata only takes in quotes.
  $boot = '2#p0,e,b"{0}\etfsboot.com"#pEF,e,b"{0}\efisys.bin"' -f $work
  $p = Start-Process $tool.FullName "-m -o -u2 -udfver102 -lWINDOWS11 -bootdata:$boot `"$files`" `"$env:DUSKBAR_SAVE`"" -Wait -PassThru -WindowStyle Hidden
  if ($p.ExitCode -ne 0) { throw "The ISO could not be written (code $($p.ExitCode))." }
}
'::97 Cleaning up'
Remove-Item -LiteralPath $work -Recurse -Force
