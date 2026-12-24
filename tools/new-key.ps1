# Makes the key that signs updates. Run once. The private half is encrypted by Windows for this user on this PC and never goes into the project.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security
$file = Join-Path $env:USERPROFILE '.duskbar\signing.key'
if (Test-Path $file) { throw "There is a key already: $file. Installed copies only trust that one, so it must not be replaced." }
New-Item (Split-Path $file) -ItemType Directory -Force | Out-Null
$rsa = New-Object Security.Cryptography.RSACng 3072
$secret = [Text.Encoding]::UTF8.GetBytes($rsa.ToXmlString($true))
[IO.File]::WriteAllBytes($file, [Security.Cryptography.ProtectedData]::Protect($secret, [Text.Encoding]::UTF8.GetBytes('Duskbar signing'), 'CurrentUser'))
[Array]::Clear($secret, 0, $secret.Length)
# Only this user may open it.
icacls $file /inheritance:r /grant:r "${env:USERNAME}:F" | Out-Null
$rsa.ToXmlString($false)
