$ErrorActionPreference = 'Stop'
if ((Get-BitLockerVolume -MountPoint $env:SystemDrive).VolumeStatus -eq 'FullyDecrypted') { 'BitLocker is already off.' }
else { Disable-BitLocker -MountPoint $env:SystemDrive | Out-Null; 'Windows is decrypting the drive in the background.' }
