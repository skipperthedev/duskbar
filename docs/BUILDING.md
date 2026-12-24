# Building

[Back to the main page](../README.md)

You need Windows, the [.NET SDK](https://dotnet.microsoft.com/download) 10 or newer, and the [Windows SDK](https://developer.microsoft.com/windows/downloads/windows-sdk/) 10.0.26100. The programs themselves use .NET Framework 4.8, which Windows already has.

```powershell
git clone https://github.com/acemakesgames/duskbar
cd duskbar
dotnet build src\Duskbar -c Release
dotnet build src\Cleaner -c Release
```

The programs end up in `%TEMP%\Duskbar-build\bin`. `publish.cmd` tests and builds both, puts them in `app`, and starts Duskbar.

## Tests

```powershell
dotnet test tests\Cleaner.Tests -c Release
dotnet test tests\Duskbar.Tests -c Release
```

The Duskbar tests open windows for a moment, so leave the mouse alone while they run. Nothing real is changed: the Cleaner's tests use a pretend registry.

## Where things are

| Folder | What is in it |
|---|---|
| `src/Duskbar/Core` | Windows, sound, music, clipboard, settings, updates |
| `src/Duskbar/UI` | The notch and its tabs, dock, Start, settings, themes |
| `src/Duskbar/Guide` | Live help: the screen, the microphone, the AIs, the pointer |
| `src/Cleaner/Core` | The tweak engine with Undo, uninstaller, WinGet |
| `src/Cleaner/Data` | Lists of tweaks and apps |
| `src/Cleaner/Scripts` | The PowerShell scripts it runs, in plain sight |
| `tools` | Release, signing key and data import |

## Your own version

Read [sections 2 to 5 of the license](../LICENSE.md) first. Then change the name, make your own key with `tools\new-key.ps1`, and put your public key and your address in `src/Duskbar/Core/Update.cs`. Updates signed by the original key are then no longer accepted, and yours are.

## Releases

`tools\release.ps1 -Version 1.1.0` tests, builds, signs and uploads. The signing key is only on the author's PC. A GitHub workflow turns the signed files into a release and can't sign anything itself.
