# "Publish to git": tests, builds, signs and uploads a new version. Every copy with automatic updates gets it within about a day.
#   tools\release.ps1 -Version 1.1.0
# Write what is new in CHANGELOG.md under "## 1.1.0" first. -Try does everything except uploading.
param([Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version, [switch]$Try, [switch]$Tested)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security, System.IO.Compression.FileSystem
$root = Split-Path $PSScriptRoot; Set-Location $root
function Run([scriptblock]$what) { $global:LASTEXITCODE = 0; & $what; if ($LASTEXITCODE -ne 0) { throw "Stopped: $what" } }
$utf8 = New-Object Text.UTF8Encoding $false

$props = [IO.File]::ReadAllText("$root\Directory.Build.props"); $was = [regex]::Match($props, '<Version>([^<]+)').Groups[1].Value
if ([version]$Version -lt [version]$was) { throw "$Version is older than $was." }
$log = [IO.File]::ReadAllText("$root\CHANGELOG.md"); $m = [regex]::Match($log, "(?ms)^## $([regex]::Escape($Version))\b[^\n]*\n(.*?)(?=^## |\z)")
if (-not $m.Success) { throw "CHANGELOG.md has no part called ## $Version." }
[IO.File]::WriteAllText("$root\Directory.Build.props", $props.Replace("<Version>$was<", "<Version>$Version<"), $utf8)

if (-not $Tested) { Run { dotnet test tests\Cleaner.Tests -c Release }; Run { dotnet test tests\Duskbar.Tests -c Release } }
Run { dotnet build src\Cleaner -c Release }; Run { dotnet build src\Duskbar -c Release }

$out = Join-Path ([IO.Path]::GetTempPath()) 'Duskbar-release'; if (Test-Path $out) { Remove-Item $out -Recurse -Force }; New-Item $out -ItemType Directory | Out-Null
$bin = Join-Path ([IO.Path]::GetTempPath()) 'Duskbar-build\bin'
Copy-Item "$bin\Duskbar\release\Duskbar.exe", "$bin\Cleaner\release\DuskbarCleaner.exe" $out
foreach ($e in 'Duskbar.exe', 'DuskbarCleaner.exe') { if (-not (Get-Item "$out\$e").VersionInfo.FileVersion.StartsWith($Version)) { throw "$e has another version." } }
$zip = "$out\Duskbar-$Version.zip"; $z = [IO.Compression.ZipFile]::Open($zip, 'Create')
foreach ($f in "$out\Duskbar.exe", "$out\DuskbarCleaner.exe", "$root\LICENSE.md", "$root\TERMS.md", "$root\PRIVACY.md", "$root\THIRD-PARTY-NOTICES.md") { [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $f, "Duskbar/$(Split-Path $f -Leaf)") | Out-Null }
$z.Dispose()
$hash = { param($f) (Get-FileHash $f -Algorithm SHA256).Hash.ToLowerInvariant() }
$files = ('Duskbar.exe', 'DuskbarCleaner.exe' | ForEach-Object { '{"name":"' + $_ + '","sha256":"' + (& $hash "$out\$_") + '","size":' + (Get-Item "$out\$_").Length + '}' }) -join ','
[IO.File]::WriteAllText("$out\update.json", '{"app":"Duskbar","version":"' + $Version + '","files":[' + $files + ']}', $utf8)

$secret = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes((Join-Path $env:USERPROFILE '.duskbar\signing.key')), [Text.Encoding]::UTF8.GetBytes('Duskbar signing'), 'CurrentUser')
$rsa = New-Object Security.Cryptography.RSACng; $rsa.FromXmlString([Text.Encoding]::UTF8.GetString($secret)); [Array]::Clear($secret, 0, $secret.Length)
$list = [IO.File]::ReadAllBytes("$out\update.json"); $sha = [Security.Cryptography.HashAlgorithmName]::SHA256; $pss = [Security.Cryptography.RSASignaturePadding]::Pss
[IO.File]::WriteAllText("$out\update.sig", [Convert]::ToBase64String($rsa.SignData($list, $sha, $pss)), $utf8)
# The app must accept what was just signed, or everyone would be left without the update.
$pub = [regex]::Match([IO.File]::ReadAllText("$root\src\Duskbar\Core\Update.cs"), 'Signer = "([^"]+)"').Groups[1].Value
$check = New-Object Security.Cryptography.RSACng; $check.FromXmlString($pub)
if (-not $check.VerifyData($list, [Convert]::FromBase64String([IO.File]::ReadAllText("$out\update.sig")), $sha, $pss)) { throw 'The signature does not fit the key inside the app.' }
[IO.File]::WriteAllText("$out\SHA256SUMS.txt", (('Duskbar.exe', 'DuskbarCleaner.exe', "Duskbar-$Version.zip" | ForEach-Object { "$(& $hash "$out\$_")  $_" }) -join "`n") + "`n", $utf8)
[IO.File]::WriteAllText("$out\NOTES.md", $m.Groups[1].Value.Trim() + "`n", $utf8)
"Signed: $out"
if ($Try) { return }

if ((git branch --show-current) -ne 'main') { throw 'Switch to the main branch first.' }
git add -A; git diff --cached --quiet; if ($LASTEXITCODE -ne 0) { Run { git commit -m "Duskbar $Version" } }
Run { git push origin main }
# The finished files travel on a branch of their own that only ever holds the newest ones. GitHub makes the release from it (.github\workflows\release.yml).
$commit = git rev-parse HEAD
[IO.File]::WriteAllText("$out\COMMIT", $commit, $utf8); [IO.File]::WriteAllText("$out\VERSION", $Version, $utf8)
New-Item "$out\.github\workflows" -ItemType Directory | Out-Null; Copy-Item "$root\.github\workflows\release.yml" "$out\.github\workflows"
Push-Location $out
try {
  $url = git -C $root remote get-url origin; $name = git -C $root config user.name; $mail = git -C $root config user.email
  Run { git init -q -b dist }; Run { git -c core.autocrlf=false add -A }
  Run { git -c user.name="$name" -c user.email="$mail" commit -q -m "Files of $Version" }
  Run { git push --force $url dist }
} finally { Pop-Location }
"Uploaded. GitHub now makes the release: https://github.com/acemakesgames/duskbar/releases"
