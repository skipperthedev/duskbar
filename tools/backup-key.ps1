# Saves a copy of the signing key that opens with a password, for example on a USB stick. Without the key no installed copy accepts another update.
# To put it back: tools\backup-key.ps1 -Restore <file>
param([string]$To = (Join-Path ([Environment]::GetFolderPath('Desktop')) 'duskbar-signing-backup.txt'), [string]$Restore)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security
$file = Join-Path $env:USERPROFILE '.duskbar\signing.key'; $extra = [Text.Encoding]::UTF8.GetBytes('Duskbar signing')
$typed = Read-Host 'Password for the backup' -AsSecureString
$word = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($typed))
if ($word.Length -lt 12) { throw 'Use at least 12 characters.' }
function Keys($salt) { (New-Object Security.Cryptography.Rfc2898DeriveBytes $word, $salt, 600000, ([Security.Cryptography.HashAlgorithmName]::SHA256)).GetBytes(64) }
$aes = [Security.Cryptography.Aes]::Create()
if ($Restore) {
  if (Test-Path $file) { throw "There is a key already: $file" }
  $all = [Convert]::FromBase64String((Get-Content $Restore -Raw)); $k = Keys $all[0..15]
  $mac = (New-Object Security.Cryptography.HMACSHA256 (,[byte[]]$k[32..63])).ComputeHash([byte[]]$all[0..($all.Length - 33)])
  if ([Convert]::ToBase64String($mac) -ne [Convert]::ToBase64String([byte[]]$all[($all.Length - 32)..($all.Length - 1)])) { throw 'Wrong password, or the file is damaged.' }
  $aes.Key = $k[0..31]; $aes.IV = $all[16..31]; $body = [byte[]]$all[32..($all.Length - 33)]
  $plain = $aes.CreateDecryptor().TransformFinalBlock($body, 0, $body.Length)
  New-Item (Split-Path $file) -ItemType Directory -Force | Out-Null
  [IO.File]::WriteAllBytes($file, [Security.Cryptography.ProtectedData]::Protect($plain, $extra, 'CurrentUser')); 'The key is back.'; return
}
$plain = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($file), $extra, 'CurrentUser')
$salt = New-Object byte[] 16; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($salt); $k = Keys $salt
$aes.Key = $k[0..31]; $aes.GenerateIV()
$body = [byte[]]($salt + $aes.IV + $aes.CreateEncryptor().TransformFinalBlock($plain, 0, $plain.Length))
$mac = (New-Object Security.Cryptography.HMACSHA256 (,[byte[]]$k[32..63])).ComputeHash($body)
[IO.File]::WriteAllText($To, [Convert]::ToBase64String([byte[]]($body + $mac))); "Saved: $To"
